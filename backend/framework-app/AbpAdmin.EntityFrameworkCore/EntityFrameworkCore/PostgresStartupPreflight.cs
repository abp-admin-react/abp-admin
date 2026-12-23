using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using Volo.Abp;

namespace AbpAdmin.EntityFrameworkCore;

public static class PostgresStartupPreflight
{
    public const string PlaceholderMarker = "CHANGE_ME";

    public static bool IsUnconfiguredPlaceholder(string? connectionString)
        => string.IsNullOrWhiteSpace(connectionString)
           || connectionString.Contains(PlaceholderMarker, StringComparison.OrdinalIgnoreCase);

    public static async Task EnsureConnectableAsync(NpgsqlConnection connection, ILogger logger)
    {
        var connectionString = connection.ConnectionString;
        if (IsUnconfiguredPlaceholder(connectionString))
        {
            var notConfigured = """

                【启动中止】PostgreSQL 连接串未配置。
                当前 ConnectionStrings:Default 为空或仍是出厂占位串。本系统仅支持 PostgreSQL（单提供程序）。

                配置方式（二选一）：
                  1. 开发：编辑 backend/framework-app/AbpAdmin.HttpApi.Host/appsettings.secrets.json
                     "ConnectionStrings": {
                       "Default": "Host=<主机>;Port=5432;Database=<库名>;Username=<用户>;Password=<密码>"
                     }
                  2. 生产/CI：环境变量 ConnectionStrings__Default（层级用双下划线）。
                配置后重启即自动建表/迁移。详见 docs/pg-migration-runbook.md。
                """;
            logger.LogCritical(notConfigured);
            throw new AbpInitializationException(notConfigured);
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString) { Timeout = 5 };
            await using var probe = new NpgsqlConnection(builder.ConnectionString);
            await probe.OpenAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == "3D000")
        {
            var shown = new NpgsqlConnectionStringBuilder(connectionString);
            var missing = $"""

                【启动中止】PostgreSQL 服务器可达，但目标库不存在。
                目标：Host={shown.Host}:{shown.Port}, Database={shown.Database}, User={shown.Username}（密码不回显）
                原因：{ex.MessageText}

                处理：先创建数据库再重启（任意 psql/管理工具执行）：
                  CREATE DATABASE "{shown.Database}";
                或把连接串指向已存在的库。详见 docs/pg-migration-runbook.md。
                """;
            logger.LogCritical(missing);
            throw new AbpInitializationException(missing, ex);
        }
        catch (Exception ex)
        {
            string displayed;
            try
            {
                var shown = new NpgsqlConnectionStringBuilder(connectionString);
                displayed = $"Host={shown.Host}:{shown.Port}, Database={shown.Database}, User={shown.Username}（密码不回显）";
            }
            catch
            {
                displayed = "（连接串无法解析，含非法关键字或格式错误——这本身就是要修的问题）";
            }

            var unreachable = $"""

                【启动中止】PostgreSQL 连不上。
                目标：{displayed}
                原因：{ex.GetBaseException().Message}

                排查：PG 服务是否启动/可达？pg_hba.conf 是否放行该用户与库？账号密码是否正确？
                连接串配置方式（二选一）：
                  1. 开发：backend/framework-app/AbpAdmin.HttpApi.Host/appsettings.secrets.json 的 ConnectionStrings:Default
                  2. 生产/CI：环境变量 ConnectionStrings__Default。
                详见 docs/pg-migration-runbook.md。
                """;
            logger.LogCritical(unreachable);
            throw new AbpInitializationException(unreachable, ex);
        }
    }

    public static Task EnsureConnectableAsync(IConfiguration configuration, ILogger logger)
    {
        var connection = new NpgsqlConnection(configuration.GetConnectionString("Default"));
        return EnsureConnectableAsync(connection, logger);
    }
}
