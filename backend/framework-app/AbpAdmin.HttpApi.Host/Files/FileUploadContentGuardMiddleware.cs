using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.HttpApi.ClientErrors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AbpAdmin.Files;

public class FileUploadContentGuardMiddleware
{
    private static readonly Dictionary<string, byte[][]> ImageSignatures = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47 } },
        [".jpg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
        [".jpeg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
        [".gif"] = new[] { new byte[] { 0x47, 0x49, 0x46, 0x38 } },
        [".webp"] = new[] { new byte[] { 0x52, 0x49, 0x46, 0x46 } },
        [".bmp"] = new[] { new byte[] { 0x42, 0x4D } },
    };

    private static readonly Dictionary<string, string[]> ScriptableTextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".svg"] = new[] { "<script", "onload=", "javascript:" },
        [".html"] = new[] { "<script" },
        [".htm"] = new[] { "<script" },
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<FileUploadContentGuardMiddleware> _logger;

    public FileUploadContentGuardMiddleware(RequestDelegate next, ILogger<FileUploadContentGuardMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = (context.Request.Path.Value ?? string.Empty).TrimEnd('/');
        var isFileUpload = HttpMethods.IsPost(context.Request.Method) &&
                           path.StartsWith("/api/file-management/file", StringComparison.OrdinalIgnoreCase) &&
                           (path.Length == "/api/file-management/file".Length ||
                            path["/api/file-management/file".Length] == '/');

        var hasBody = context.Request.ContentLength is null || context.Request.ContentLength.Value > 0;
        var contentType = context.Request.ContentType;
        var isMultipart = contentType != null &&
                          contentType.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase);
        var isJson = contentType != null &&
                     contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase);
        if (isFileUpload && hasBody && isMultipart)
        {
            context.Request.EnableBuffering();
            IFormCollection form;
            try
            {
                form = await context.Request.ReadFormAsync(context.RequestAborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException &&
                                       !context.RequestAborted.IsCancellationRequested)
            {
                await _next(context);
                return;
            }

            foreach (var file in form.Files)
            {
                var reason = await FindRejectionReasonAsync(file, context.RequestAborted);
                if (reason != null)
                {
                    await RejectAsync(context, file.FileName, reason, path);
                    return;
                }
            }

            context.Request.Body.Position = 0;
        }
        else if (isFileUpload && hasBody && isJson)
        {
            if (await ScanJsonUploadAndRejectIfNeededAsync(context, path))
            {
                return;
            }
        }

        await _next(context);
    }

    private async Task<bool> ScanJsonUploadAndRejectIfNeededAsync(HttpContext context, string path)
    {
        context.Request.EnableBuffering();

        const int MaxJsonScanBytes = 64 * 1024 * 1024;
        await using var buffered = new MemoryStream();
        var buffer = new byte[81920];
        try
        {
            while (true)
            {
                var read = await context.Request.Body.ReadAsync(buffer, context.RequestAborted);
                if (read == 0)
                {
                    break;
                }

                buffered.Write(buffer, 0, read);
                if (buffered.Length > MaxJsonScanBytes)
                {
                    await RejectAsync(context, "(json body)", "JSON 上传通道超出大小上限", path);
                    return true;
                }
            }
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }

        buffered.Position = 0;
        JsonDocument? doc;
        try
        {
            doc = await JsonDocument.ParseAsync(buffered, cancellationToken: context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException &&
                                   !context.RequestAborted.IsCancellationRequested)
        {
            context.Request.Body.Position = 0;
            await _next(context);
            return true;
        }

        using (doc)
        {
            var pairs = new List<(string Name, byte[] Bytes)>();
            if (WalkJson(doc.RootElement, pairs, out var ambiguousSlot))
            {
                await RejectAsync(context, ambiguousSlot, "重复/歧义的上传属性名（同名槽多次出现）", path);
                return true;
            }

            foreach (var (fileName, content) in pairs)
            {
                var reason = FindRejectionReason(Path.GetExtension(fileName), content.LongLength, content,
                    content.Length);
                if (reason != null)
                {
                    await RejectAsync(context, fileName, reason, path);
                    return true;
                }
            }
        }

        context.Request.Body.Position = 0;
        return false;
    }

    private async Task RejectAsync(HttpContext context, string fileName, string reason, string path)
    {
        _logger.LogWarning(
            "上传被内容防线拒绝：{FileName}（扩展名 {Extension}，原因 {Reason}），路径 {Path}",
            fileName, Path.GetExtension(fileName), reason, path);

        var dispatcher = context.RequestServices?.GetService<ClientErrorHttpDispatcher>();
        if (dispatcher == null)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await dispatcher.WriteKnownAsync(
            context,
            AbpAdminDomainErrorCodes.Files.ContentMismatch,
            StatusCodes.Status400BadRequest,
            new Dictionary<string, object?>
            {
                ["fileName"] = fileName,
                ["reason"] = reason,
            });
    }

    private static bool WalkJson(JsonElement element, List<(string Name, byte[] Bytes)> pairs, out string ambiguousSlot)
    {
        ambiguousSlot = string.Empty;
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = (List<string>?)null;
            var contents = (List<byte[]>?)null;
            var nameSlotHits = 0;
            var byteSlotHits = 0;

            foreach (var property in element.EnumerateObject())
            {
                var isNameSlot = IsSlot(property.Name, "fileName") || IsSlot(property.Name, "fileNames");
                var isByteSlot = IsSlot(property.Name, "content") || IsSlot(property.Name, "fileContents");
                if (!isNameSlot && !isByteSlot)
                {
                    continue;
                }

                names ??= new List<string>();
                contents ??= new List<byte[]>();
                if (isNameSlot)
                {
                    if (++nameSlotHits > 1)
                    {
                        ambiguousSlot = property.Name;
                        return true;
                    }

                    AddStringValues(property.Value, names);
                }
                else
                {
                    if (++byteSlotHits > 1)
                    {
                        ambiguousSlot = property.Name;
                        return true;
                    }

                    AddByteValues(property.Value, contents);
                }
            }

            if (contents is { Count: > 0 })
            {
                for (var i = 0; i < contents.Count; i++)
                {
                    pairs.Add((names is { Count: > 0 } ? names[Math.Min(i, names.Count - 1)] : string.Empty, contents[i]));
                }
            }

            foreach (var property in element.EnumerateObject())
            {
                if (WalkJson(property.Value, pairs, out ambiguousSlot))
                {
                    return true;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (WalkJson(item, pairs, out ambiguousSlot))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsSlot(string propertyName, string slotName) =>
        string.Equals(propertyName, slotName, StringComparison.OrdinalIgnoreCase);

    private static void AddStringValues(JsonElement value, List<string> into)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            into.Add(value.GetString() ?? string.Empty);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    into.Add(item.GetString() ?? string.Empty);
                }
            }
        }
    }

    private static void AddByteValues(JsonElement value, List<byte[]> into)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            try
            {
                into.Add(value.GetBytesFromBase64());
            }
            catch (FormatException)
            {
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    try
                    {
                        into.Add(item.GetBytesFromBase64());
                    }
                    catch (FormatException)
                    {
                    }
                }
            }
        }
    }

    private static async Task<string?> FindRejectionReasonAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrEmpty(extension))
        {
            return "缺少文件扩展名";
        }

        const int ProbeLength = 8192;
        var head = new byte[ProbeLength];
        var total = 0;
        await using (var stream = file.OpenReadStream())
        {
            int read;
            while (total < ProbeLength &&
                   (read = await stream.ReadAsync(head.AsMemory(total, ProbeLength - total), cancellationToken)) > 0)
            {
                total += read;
            }
        }

        return FindRejectionReason(extension, file.Length, head, total);
    }

    private static string? FindRejectionReason(string extension, long length, byte[] head, int totalRead)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return "缺少文件扩展名";
        }

        if (length == 0)
        {
            return "零字节文件";
        }

        if (ImageSignatures.TryGetValue(extension, out var signatures))
        {
            var matches = signatures.Any(sig =>
                totalRead >= sig.Length && sig.SequenceEqual(head.Take(sig.Length)));
            if (!matches)
            {
                return "图片签名与扩展名不匹配（疑似改名文件）";
            }
        }

        if (ScriptableTextExtensions.TryGetValue(extension, out var markers))
        {
            var sample = Encoding.UTF8.GetString(head, 0, Math.Min(totalRead, 8192));
            if (markers.Any(m => sample.Contains(m, StringComparison.OrdinalIgnoreCase)))
            {
                return "文本内容包含不允许的脚本标记";
            }
        }

        return null;
    }
}

public static class FileUploadContentGuardMiddlewareExtensions
{
    public static IApplicationBuilder UseFileUploadContentGuard(this IApplicationBuilder app)
    {
        return app.UseMiddleware<FileUploadContentGuardMiddleware>();
    }
}
