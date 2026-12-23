using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Webhooks.Data;

/// <summary>迁移循环会切换租户连接。须在每轮解析 DbContext，构造时缓存会把迁移应用到错误的数据库。</summary>
public class WebhooksDbSchemaMigrator : IAbpAdminDbSchemaMigrator, ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public WebhooksDbSchemaMigrator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task MigrateAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<WebhooksDbContext>();

        await EnsureHistoryTableAsync(dbContext);

        await dbContext.Database.MigrateAsync();
    }

    private static async Task EnsureHistoryTableAsync(WebhooksDbContext dbContext)
    {
        var db = dbContext.Database.GetDbConnection();
        var opened = false;
        if (db.State != System.Data.ConnectionState.Open)
        {
            await db.OpenAsync();
            opened = true;
        }

        try
        {
            await using var cmd = db.CreateCommand();
            cmd.CommandText = $"""
                CREATE TABLE IF NOT EXISTS {GetHistoryTableSql(WebhooksHistorySchema)} (
                    "MigrationId" character varying(150) NOT NULL,
                    "ProductVersion" character varying(32) NOT NULL,
                    CONSTRAINT "PK_{AbpAdminWebhooksConsts.SchemaHistoryTable}" PRIMARY KEY ("MigrationId")
                );
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            if (opened)
            {
                await db.CloseAsync();
            }
        }
    }

    internal static string GetHistoryTableSql(string? schema)
    {
        using var identifiers = new NpgsqlCommandBuilder();
        var table = identifiers.QuoteIdentifier(AbpAdminWebhooksConsts.SchemaHistoryTable);
        return string.IsNullOrWhiteSpace(schema) ? table : $"{identifiers.QuoteIdentifier(schema)}.{table}";
    }

    public static string? WebhooksHistorySchema { get; set; }

    public async Task<bool> HasPendingAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<WebhooksDbContext>();
        return (await dbContext.Database.GetPendingMigrationsAsync()).Any();
    }
}
