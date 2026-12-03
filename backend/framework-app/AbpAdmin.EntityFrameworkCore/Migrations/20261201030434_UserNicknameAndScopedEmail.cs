using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AbpAdmin.Migrations
{
    /// <inheritdoc />
    public partial class UserNicknameAndScopedEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Keep existing accounts untouched and tell the operator which account IDs need review.
            migrationBuilder.Sql("""
                LOCK TABLE "AbpUsers" IN SHARE ROW EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM "AbpUsers" WHERE NOT "IsDeleted"
                        GROUP BY "TenantId", "NormalizedEmail" HAVING count(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Multiple non-deleted users share an email in the same tenant or host.'
                            USING HINT = 'Review these account IDs, correct their email addresses, then retry the migration: SELECT "TenantId", array_agg("Id") FROM "AbpUsers" WHERE NOT "IsDeleted" GROUP BY "TenantId", "NormalizedEmail" HAVING count(*) > 1';
                    END IF;
                END $$;
                """);

            migrationBuilder.AddColumn<string>(
                name: "Nickname",
                table: "AbpUsers",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            // ABP now stores Nickname only in the mapped column. Move valid legacy values and retire the old key.
            migrationBuilder.Sql("""
                WITH legacy AS (
                    SELECT "Id", CASE WHEN pg_input_is_valid("ExtraProperties", 'jsonb')
                                      THEN "ExtraProperties"::jsonb END AS properties
                    FROM "AbpUsers"
                    WHERE NOT "IsDeleted"
                ), candidates AS (
                    SELECT "Id", properties, properties ->> 'Nickname' AS original
                    FROM legacy
                    WHERE jsonb_typeof(properties) = 'object' AND properties ? 'Nickname'
                ), nicknames AS (
                    SELECT "Id", properties, original,
                           btrim(original, U&' \00A0\1680\2000\2001\2002\2003\2004\2005\2006\2007\2008\2009\200A\2028\2029\202F\205F\3000') AS nickname
                    FROM candidates
                )
                UPDATE "AbpUsers" AS u
                SET "Nickname" = CASE
                        WHEN jsonb_typeof(n.properties -> 'Nickname') = 'string'
                             AND n.original !~ U&'[\0001-\001F\007F-\009F]'
                             AND char_length(n.nickname) + regexp_count(n.nickname, U&'[\+010000-\+10FFFF]') BETWEEN 1 AND 64
                             AND n.nickname !~ '^[^@]+@[^@]+$'
                        THEN n.nickname
                    END,
                    "ExtraProperties" = (n.properties - 'Nickname')::text
                FROM nicknames AS n
                WHERE u."Id" = n."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "UX_AbpUsers_TenantId_NormalizedEmail_Active",
                table: "AbpUsers",
                columns: new[] { "TenantId", "NormalizedEmail" },
                unique: true,
                filter: "NOT \"IsDeleted\"")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous model reads Nickname from JSON. Include nicknames added or changed since the upgrade.
            migrationBuilder.Sql("""
                LOCK TABLE "AbpUsers" IN SHARE ROW EXCLUSIVE MODE;
                UPDATE "AbpUsers"
                SET "ExtraProperties" = ("ExtraProperties"::jsonb || jsonb_build_object('Nickname', "Nickname"))::text
                WHERE NOT "IsDeleted" AND "Nickname" IS NOT NULL;
                """);

            migrationBuilder.DropIndex(
                name: "UX_AbpUsers_TenantId_NormalizedEmail_Active",
                table: "AbpUsers");

            migrationBuilder.DropColumn(
                name: "Nickname",
                table: "AbpUsers");
        }
    }
}
