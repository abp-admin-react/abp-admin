using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FileSignatures;
using FileSignatures.Formats;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Imaging;

public class FileSignaturesImageContentValidator : IImageContentValidator, ITransientDependency
{
    private static readonly IReadOnlyDictionary<string, Type> ExpectedFormats = new Dictionary<string, Type>
    {
        [".jpg"] = typeof(Jpeg),
        [".jpeg"] = typeof(Jpeg),
        [".png"] = typeof(Png),
        [".webp"] = typeof(Webp),
        [".gif"] = typeof(Gif),
        [".bmp"] = typeof(Bmp),
    };

    private static readonly Lazy<IFileFormatInspector> Inspector =
        new(() => new FileFormatInspector(FileFormatLocator.GetFormats()));

    public virtual Task ValidateAsync(Stream stream, string extension, IReadOnlyList<string> allowedExtensions)
    {
        Check.NotNull(stream, nameof(stream));
        if (!stream.CanSeek)
        {
            throw new ArgumentException($"{nameof(stream)} 必须可 Seek。", nameof(stream));
        }

        var normalizedExtension = NormalizeExtension(extension);

        if (!allowedExtensions.Select(NormalizeExtension).Contains(normalizedExtension))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Imaging.InvalidImageExtension)
                .WithData("Extension", normalizedExtension);
        }

        if (!ExpectedFormats.TryGetValue(normalizedExtension, out var expectedFormatType))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Imaging.InvalidImageExtension)
                .WithData("Extension", normalizedExtension);
        }

        var position = stream.Position;
        try
        {
            var detected = Inspector.Value.DetermineFileFormat(stream);
            if (detected is null || !expectedFormatType.IsInstanceOfType(detected))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Imaging.InvalidImageContent)
                    .WithData("Extension", normalizedExtension)
                    .WithData("DetectedMediaType", detected?.MediaType ?? "(unrecognized)");
            }
        }
        finally
        {
            stream.Position = position;
        }

        return Task.CompletedTask;
    }

    public static IReadOnlyList<string> GetUnrecognizableExtensions(IEnumerable<string> extensions)
    {
        var knownFormats = FileFormatLocator.GetFormats().ToList();
        return extensions
            .Select(NormalizeExtension)
            .Where(ext =>
                !ExpectedFormats.TryGetValue(ext, out var expectedType) ||
                !knownFormats.Any(format => expectedType.IsInstanceOfType(format)))
            .ToList();
    }

    public static string NormalizeExtension(string extension)
    {
        var normalized = (extension ?? string.Empty).Trim().ToLowerInvariant();
        return normalized.StartsWith('.') ? normalized : "." + normalized;
    }
}
