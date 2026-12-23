using AbpAdmin.Webhooks;
using AbpAdmin.Webhooks.Data;
using Shouldly;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore;

public class WebhooksHistoryTableSqlTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Null_or_blank_schema_yields_unqualified_table(string? schema)
    {
        WebhooksDbSchemaMigrator.GetHistoryTableSql(schema)
            .ShouldBe($"\"{AbpAdminWebhooksConsts.SchemaHistoryTable}\"");
    }

    [Theory]
    [InlineData("app", "\"app\".\"__AbpAdminWebhooks_EFMigrationsHistory\"")]
    [InlineData("tenant_a", "\"tenant_a\".\"__AbpAdminWebhooks_EFMigrationsHistory\"")]
    [InlineData("a\"--", "\"a\"\"--\".\"__AbpAdminWebhooks_EFMigrationsHistory\"")]
    [InlineData("x\"; DROP TABLE t;--", "\"x\"\"; DROP TABLE t;--\".\"__AbpAdminWebhooks_EFMigrationsHistory\"")]
    public void Schema_is_double_quote_escaped(string schema, string expected)
    {
        WebhooksDbSchemaMigrator.GetHistoryTableSql(schema).ShouldBe(expected);
    }
}
