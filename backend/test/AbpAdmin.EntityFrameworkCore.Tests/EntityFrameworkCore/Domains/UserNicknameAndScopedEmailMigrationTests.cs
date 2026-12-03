using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Shouldly;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Domains;

public class UserNicknameAndScopedEmailMigrationTests
{
    [Fact]
    public async Task Upgrade_preserves_existing_accounts_and_requires_a_decision_on_legacy_conflicts()
    {
        const string previousMigration = "20261113055238_RemoveEasyAbpPaymentService";
        const string newMigration = "20261201030434_UserNicknameAndScopedEmail";
        var schema = "scoped_email_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(AbpAdminTestPg.ContainerConnectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", admin))
            await create.ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(AbpAdminTestPg.ContainerConnectionString)
            {
                SearchPath = schema, Pooling = false,
            }.ConnectionString;
            await using var db = new AbpAdminDbContext(new DbContextOptionsBuilder<AbpAdminDbContext>().UseNpgsql(connection).Options);
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(previousMigration);
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "AbpUsers" ("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "SecurityStamp",
                    "IsActive", "ShouldChangePasswordOnNextLogin", "EntityVersion", "ExtraProperties", "ConcurrencyStamp", "CreationTime")
                SELECT gen_random_uuid(), login, upper(login), 'duplicate@example.test', 'DUPLICATE@EXAMPLE.TEST',
                    'seed', true, false, 0, '{{}}', 'seed', now() FROM (VALUES ('legacy-a'), ('legacy-b')) AS seed(login)
                """);

            var error = await Should.ThrowAsync<PostgresException>(() => migrator.MigrateAsync(newMigration));
            error.Hint.ShouldNotBeNull().ShouldContain("array_agg(\"Id\")");
            (await db.Database.GetAppliedMigrationsAsync()).ShouldNotContain(newMigration);
            (await db.Database.SqlQueryRaw<int>("""SELECT count(*)::int AS "Value" FROM "AbpUsers" WHERE NOT "IsDeleted" """).SingleAsync())
                .ShouldBe(2);

            // 模拟管理员释放冲突邮箱，再用正式的旧 JSON 格式写入可迁移和无效的昵称。
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE "AbpUsers"
                SET "ExtraProperties" = jsonb_build_object('Nickname', '　历史昵称　', 'Unrelated', 'kept')::text
                WHERE "UserName" = 'legacy-a';
                UPDATE "AbpUsers"
                SET "IsDeleted" = true, "ExtraProperties" = jsonb_build_object('Nickname', 'soft-deleted')::text
                WHERE "UserName" = 'legacy-b';
                INSERT INTO "AbpUsers" ("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "SecurityStamp",
                    "IsActive", "ShouldChangePasswordOnNextLogin", "EntityVersion", "ExtraProperties", "ConcurrencyStamp", "CreationTime")
                SELECT gen_random_uuid(), login, upper(login), login || '@example.test', upper(login) || '@EXAMPLE.TEST',
                    'seed', true, false, 0, jsonb_build_object('Nickname', nickname)::text, 'seed', now()
                FROM (VALUES
                    ('invalid-email', to_jsonb('private@example.test'::text)),
                    ('invalid-length', to_jsonb(repeat('😀', 33))),
                    ('invalid-control', to_jsonb(U&'nick\0085name'::text)),
                    ('invalid-blank', to_jsonb('　 '::text)),
                    ('invalid-number', '7'::jsonb)
                ) AS seed(login, nickname);
                """);
            await migrator.MigrateAsync(newMigration);
            (await db.Database.SqlQueryRaw<string>("""SELECT "Nickname" AS "Value" FROM "AbpUsers" WHERE "Nickname" IS NOT NULL """)
                .ToArrayAsync()).ShouldBe(new[] { "历史昵称" });
            (await db.Database.SqlQueryRaw<string>(
                """SELECT "ExtraProperties"::jsonb ->> 'Unrelated' AS "Value" FROM "AbpUsers" WHERE "UserName" = 'legacy-a' """)
                .SingleAsync()).ShouldBe("kept");
            (await db.Database.SqlQueryRaw<int>(
                """SELECT count(*)::int AS "Value" FROM "AbpUsers" WHERE NOT "IsDeleted" AND "ExtraProperties"::jsonb ? 'Nickname' """)
                .SingleAsync()).ShouldBe(0);

            // 回滚要留下升级后的最新昵称，也不能把已删除账号的残留列值写回 JSON。
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE "AbpUsers" SET "Nickname" = '修改后的昵称' WHERE "UserName" = 'legacy-a';
                UPDATE "AbpUsers" SET "Nickname" = '新昵称' WHERE "UserName" = 'invalid-email';
                UPDATE "AbpUsers" SET "Nickname" = 'never restore', "ExtraProperties" = jsonb_build_object()::text WHERE "UserName" = 'legacy-b';
                """);
            await migrator.MigrateAsync(previousMigration);
            (await db.Database.SqlQueryRaw<string>(
                """
                SELECT "ExtraProperties"::jsonb ->> 'Nickname' AS "Value" FROM "AbpUsers"
                WHERE "ExtraProperties"::jsonb ? 'Nickname' ORDER BY "UserName"
                """).ToArrayAsync()).ShouldBe(new[] { "新昵称", "修改后的昵称" });
            (await db.Database.SqlQueryRaw<bool>("""SELECT to_regclass('"UX_AbpUsers_TenantId_NormalizedEmail_Active"') IS NULL AS "Value" """)
                .SingleAsync()).ShouldBeTrue();
        }
        finally
        {
            await using var cleanup = new NpgsqlCommand($"DROP SCHEMA \"{schema}\" CASCADE", admin);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
