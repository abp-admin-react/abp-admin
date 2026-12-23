using System;
using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace AbpAdmin.EntityFrameworkCore;

public static class DesignTimeDbContextOptions
{
    public static DbContextOptions<TContext> Create<TContext>(string? historyTable = null)
        where TContext : DbContext
    {
        var connectionString = LoadConnectionString();
        var builder = new DbContextOptionsBuilder<TContext>();
        return historyTable == null
            ? builder.UseNpgsql(connectionString).Options
            : builder.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable(historyTable)).Options;
    }

    public static DbContextOptions<TContext> CreateWithHistorySchema<TContext>(string historyTable)
        where TContext : DbContext
    {
        var (schema, connectionString) = MigrationHistorySchemaResolver.Resolve(LoadConnectionString());
        return new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable(historyTable, schema))
            .Options;
    }

    private static string LoadConnectionString()
    {
        // 外部约束：Npgsql 设计时与运行时须使用相同的时间戳映射。修改风险：映射不一致会使迁移误改列类型。
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AbpAdmin.slnx")))
        {
            root = root.Parent;
        }

        if (root == null)
        {
            throw new InvalidOperationException(
                $"未能定位仓库根（AbpAdmin.slnx）——设计时工厂从 '{AppContext.BaseDirectory}' 向上查找失败。");
        }

        var app = Path.Combine(root.FullName, "framework-app");
        var host = Path.Combine(app, "AbpAdmin.HttpApi.Host");
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(host, "appsettings.json"), optional: false, reloadOnChange: false)
            .AddJsonFile(Path.Combine(host, "Configuration", "Database.json"), optional: true, reloadOnChange: false)
            .AddJsonFile(Path.Combine(host, "appsettings.secrets.json"), optional: true, reloadOnChange: false)
            .AddJsonFile(Path.Combine(app, "AbpAdmin.DbMigrator", "appsettings.json"), optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();

        return configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "设计时迁移需要 ConnectionStrings:Default——按 Configuration/Database.json.example 配好数据库连接串（或临时用环境变量 ConnectionStrings__Default）。");
    }
}
