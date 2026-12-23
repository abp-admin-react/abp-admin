using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shouldly;
using Xunit;

namespace AbpAdmin.ClientErrors;

[Collection("AdminErrorEndpointRegistry")]
public class ErrorResponseProducerInventoryTests
{
    private static readonly string SnapshotPath = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "ClientErrors", "Snapshots",
        "error-response-producers.json");

    private static ErrorResponseProducerSnapshot LoadSnapshot()
    {
        if (!File.Exists(SnapshotPath))
        {
            throw new FileNotFoundException(
                $"快照文件不存在：{SnapshotPath}。请确保快照文件已提交到仓库。");
        }

        var json = File.ReadAllText(SnapshotPath);
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };
        var snapshot = JsonSerializer.Deserialize<ErrorResponseProducerSnapshot>(json, options);

        return snapshot ?? throw new InvalidOperationException("快照反序列化失败：根对象为 null。");
    }

    private static List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)> ScanProductionErrorProducers()
    {
        var actualProducers = new List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)>();

        var repoRoot = HostTestSources.Root;

        var hostModulePath = Path.Combine(repoRoot, "backend", "framework-app", "AbpAdmin.HttpApi.Host", "AbpAdminHttpApiHostModule.cs");
        if (!File.Exists(hostModulePath))
        {
            throw new FileNotFoundException($"无法找到 HostModule.cs: {hostModulePath}");
        }

        var hostModuleCode = File.ReadAllText(hostModulePath);

        var extensionMethodRegistrations = ScanExtensionMethodRegistrations(hostModuleCode);
        actualProducers.AddRange(extensionMethodRegistrations);

        var middlewareRegistrations = ScanUseMiddlewareRegistrations(hostModuleCode);
        actualProducers.AddRange(middlewareRegistrations);

        var cookieEventRegistrations = ScanCookieEventRegistrations(hostModuleCode);
        actualProducers.AddRange(cookieEventRegistrations);

        if (hostModuleCode.Contains("UseMultiTenancy"))
        {
            actualProducers.Add((
                "AbpAdminHttpApiHostModule.TenantMismatch",
                "AbpAdmin.HttpApi.Host/AbpAdminHttpApiHostModule.cs",
                "AbpAdminHttpApiHostModule",
                "OnTenantValidationFailure",
                ErrorProtocol.AbpEnvelope,
                new List<string>()
            ));
        }

        actualProducers.AddRange(ScanActionResultHelpers(repoRoot));

        return actualProducers;
    }

    private static List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)> ScanActionResultHelpers(string repoRoot)
    {
        var result = new List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)>();
        var files = new (string relative, string exitId, string declaringType, string methodName)[]
        {
            ("backend/framework-app/AbpAdmin.HttpApi/Controllers/FileShareController.cs",
                "FileShareController.DownloadByTokenAsync(String)",
                "FileShareController",
                "DownloadByTokenAsync"),
            ("backend/framework-app/AbpAdmin.HttpApi/Controllers/AuditLogExportController.cs",
                "AuditLogExportController.GetExportFileAsync(Guid)",
                "AuditLogExportController",
                "GetExportFileAsync"),
            ("backend/framework-app/AbpAdmin.HttpApi/Controllers/UserExportController.cs",
                "UserExportController.GetExportFileAsync(Guid)",
                "UserExportController",
                "GetExportFileAsync"),
            ("backend/framework-app/AbpAdmin.HttpApi/Controllers/GdprDownloadController.cs",
                "GdprDownloadController.DownloadAsync(Guid,String)",
                "GdprDownloadController",
                "DownloadAsync"),
        };

        foreach (var file in files)
        {
            var path = Path.Combine(repoRoot, file.relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                continue;
            }

            var code = File.ReadAllText(path);
            if (code.Contains("ClientErrorActionResults.", StringComparison.Ordinal))
            {
                result.Add((
                    file.exitId,
                    file.relative.Replace("backend/framework-app/", string.Empty),
                    file.declaringType,
                    file.methodName,
                    ErrorProtocol.AbpEnvelope,
                    new List<string>()));
            }
        }

        return result;
    }

    private static List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)> ScanExtensionMethodRegistrations(string hostModuleCode)
    {
        var result = new List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)>();

        if (hostModuleCode.Contains("UseFriendlyBusinessException()") || hostModuleCode.Contains("app.UseFriendlyBusinessException"))
        {
            result.Add((
                "FriendlyBusinessExceptionMiddleware.InvokeAsync()",
                "AbpAdmin.HttpApi.Host/FriendlyBusinessExceptionMiddleware.cs",
                "FriendlyBusinessExceptionMiddleware",
                "InvokeAsync",
                ErrorProtocol.AbpEnvelope,
                new List<string>()
            ));
        }

        if (hostModuleCode.Contains("UseFileUploadContentGuard()") || hostModuleCode.Contains("app.UseFileUploadContentGuard"))
        {
            result.Add((
                "FileUploadContentGuardMiddleware.InvokeAsync()",
                "AbpAdmin.HttpApi.Host/Files/FileUploadContentGuardMiddleware.cs",
                "FileUploadContentGuardMiddleware",
                "InvokeAsync",
                ErrorProtocol.AbpEnvelope,
                new List<string> { "fileName", "reason" }
            ));
        }

        return result;
    }

    private static List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)> ScanUseMiddlewareRegistrations(string hostModuleCode)
    {
        var result = new List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)>();

        var knownMiddlewareTypes = new Dictionary<string, (string exitId, string filePath, ErrorProtocol protocol, List<string> approvedFields)>(StringComparer.OrdinalIgnoreCase)
        {
            ["TokenEndpointRateLimitingMiddleware"] = ("TokenEndpointRateLimitingMiddleware.InvokeAsync()", "AbpAdmin.HttpApi.Host/OpenIddict/TokenEndpointRateLimitingMiddleware.cs", ErrorProtocol.OAuth, new List<string>()),
            ["IdentitySessionValidationMiddleware"] = ("IdentitySessionValidationMiddleware.InvokeAsync()", "AbpAdmin.HttpApi.Host/Identity/IdentitySessionValidationMiddleware.cs", ErrorProtocol.AbpEnvelope, new List<string>()),
        };

        var lines = hostModuleCode.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];

            if (line.TrimStart().StartsWith("//"))
            {
                continue;
            }

            var useMiddlewareIndex = line.IndexOf("UseMiddleware<");
            if (useMiddlewareIndex >= 0)
            {
                var start = useMiddlewareIndex + "UseMiddleware<".Length;
                var end = line.IndexOf('>', start);
                if (end > start)
                {
                    var fullTypeName = line.Substring(start, end - start).Trim();

                    var shortName = fullTypeName;
                    if (fullTypeName.Contains('.'))
                    {
                        shortName = fullTypeName.Substring(fullTypeName.LastIndexOf('.') + 1);
                    }

                    if (knownMiddlewareTypes.TryGetValue(shortName, out var info))
                    {
                        result.Add((
                            info.exitId,
                            info.filePath,
                            shortName,
                            "InvokeAsync",
                            info.protocol,
                            info.approvedFields
                        ));
                    }
                }
            }
        }

        return result;
    }

    private static List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)> ScanCookieEventRegistrations(string hostModuleCode)
    {
        var result = new List<(string ExitId, string FilePath, string DeclaringType, string MethodName, ErrorProtocol Protocol, List<string> ApprovedDataFields)>();

        if (hostModuleCode.Contains("OnRedirectToLogin"))
        {
            result.Add((
                "CookieAuthenticationEvents.OnRedirectToLogin",
                "AbpAdmin.HttpApi.Host/AbpAdminHttpApiHostModule.cs",
                "CookieAuthenticationEvents",
                "OnRedirectToLogin",
                ErrorProtocol.AbpEnvelope,
                new List<string>()
            ));
        }

        if (hostModuleCode.Contains("OnRedirectToAccessDenied"))
        {
            result.Add((
                "CookieAuthenticationEvents.OnRedirectToAccessDenied",
                "AbpAdmin.HttpApi.Host/AbpAdminHttpApiHostModule.cs",
                "CookieAuthenticationEvents",
                "OnRedirectToAccessDenied",
                ErrorProtocol.AbpEnvelope,
                new List<string>()
            ));
        }

        return result;
    }

    [Fact]
    public void ErrorProducer_Snapshot_Should_Match_ProductionCode()
    {
        var snapshot = LoadSnapshot();
        snapshot.SchemaVersion.ShouldBe(1, "快照 schema 版本必须为 1。");
        snapshot.Producers.Count.ShouldBeGreaterThan(0, "快照必须包含至少一个生产者。");

        var actualProducers = ScanProductionErrorProducers();
        actualProducers.Count.ShouldBeGreaterThan(0, "生产代码必须包含至少一个错误写出点。");

        var expectedByExitId = snapshot.Producers
            .Where(p => !string.IsNullOrEmpty(p.AssociatedExitId))
            .ToDictionary(p => p.AssociatedExitId!, p => p);

        var actualByExitId = actualProducers
            .ToDictionary(p => p.ExitId, p => p);

        var staleInSnapshot = expectedByExitId.Keys
            .Except(actualByExitId.Keys)
            .OrderBy(k => k)
            .ToList();

        staleInSnapshot.ShouldBeEmpty(
            $"快照过期：以下 ExitId 在快照中存在但生产代码中已删除或重命名：{string.Join(", ", staleInSnapshot)}。" +
            "请更新快照或确认生产代码变更。");

        var missingInSnapshot = actualByExitId.Keys
            .Except(expectedByExitId.Keys)
            .OrderBy(k => k)
            .ToList();

        missingInSnapshot.ShouldBeEmpty(
            $"发现新的错误写出点：以下 ExitId 在生产代码中存在但快照中未登记：{string.Join(", ", missingInSnapshot)}。" +
            "请登记到快照或确认是否为错误写出点。");

        foreach (var (exitId, expected) in expectedByExitId)
        {
            var actual = actualByExitId[exitId];

            actual.Protocol.ShouldBe(expected.Protocol,
                $"ExitId {exitId} 的 Protocol 不匹配：期望 {expected.Protocol}，实际 {actual.Protocol}。" +
                "请同步快照与生产代码。");

            actual.DeclaringType.ShouldBe(expected.DeclaringType,
                $"ExitId {exitId} 的 DeclaringType 不匹配：期望 {expected.DeclaringType}，实际 {actual.DeclaringType}。" +
                "请同步快照与生产代码。");

            actual.MethodName.ShouldBe(expected.MethodName,
                $"ExitId {exitId} 的 MethodName 不匹配：期望 {expected.MethodName}，实际 {actual.MethodName}。" +
                "请同步快照与生产代码。");
        }
    }

}

public sealed record ErrorResponseProducerCandidate
{
    public required string SourceId { get; init; }
    public required string FilePath { get; init; }
    public required string DeclaringType { get; init; }
    public required string MethodName { get; init; }
    public required string CallPattern { get; init; }
    public string? AssociatedExitId { get; init; }
    public ErrorProtocol Protocol { get; init; }
    public bool IsErrorOutput { get; init; }
    public IReadOnlyList<string> ApprovedDataFields { get; init; } = [];
    public string? Notes { get; init; }
}

public sealed record ErrorResponseProducerSnapshot
{
    public DateTime GeneratedAt { get; init; }
    public int SchemaVersion { get; init; }
    public IReadOnlyList<ErrorResponseProducerCandidate> Producers { get; init; } = [];
}
