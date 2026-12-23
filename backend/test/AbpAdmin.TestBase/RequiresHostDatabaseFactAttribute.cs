using System;
using System.IO;
using System.Text.Json;
using Xunit;

namespace AbpAdmin;

public sealed class RequiresHostDatabaseFactAttribute : FactAttribute
{
    public const string OverrideEnvVar = "ConnectionStrings__Default";

    public RequiresHostDatabaseFactAttribute()
    {
        if (AbpAdminTestPg.LastContainerStartError == null)
            AbpAdminTestPg.TrySetHostOverrideEnvVar();

        if (TryResolveOverride() == null)
        {
            Skip = "SKIPPED: 宿主连接串无真实覆盖（环境变量 ConnectionStrings__Default 或 " +
                   "framework-app/AbpAdmin.HttpApi.Host/appsettings.secrets.json 均未提供 ConnectionStrings:Default；" +
                   "tracked 占位串不算配置）——真库用例，无凭证跳过" +
                   (AbpAdminTestPg.LastContainerStartError is { } containerError
                       ? $"。容器接线失败原因：{containerError}"
                       : string.Empty);
        }
    }

    public static string? TryResolveOverride()
    {
        var envConn = Environment.GetEnvironmentVariable(OverrideEnvVar);
        if (!string.IsNullOrWhiteSpace(envConn))
        {
            return Normalize(envConn);
        }

        var repoRoot = FindRepoRoot();
        if (repoRoot == null)
        {
            return null;
        }

        var secretsPath = Path.Combine(repoRoot, "framework-app", "AbpAdmin.HttpApi.Host", "appsettings.secrets.json");
        if (!File.Exists(secretsPath))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(
            File.ReadAllText(secretsPath),
            new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        if (!doc.RootElement.TryGetProperty("ConnectionStrings", out var connections) ||
            connections.ValueKind != JsonValueKind.Object ||
            !connections.TryGetProperty("Default", out var def) ||
            def.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return Normalize(def.GetString());
    }

    private static string? Normalize(string? conn) =>
        string.IsNullOrWhiteSpace(conn) || conn.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)
            ? null
            : conn;

    private static string? FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AbpAdmin.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName;
    }
}
