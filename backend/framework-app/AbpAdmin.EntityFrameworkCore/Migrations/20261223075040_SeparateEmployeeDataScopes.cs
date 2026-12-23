using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AbpAdmin.Migrations;

/// <inheritdoc />
public partial class _20261223075040_SeparateEmployeeDataScopes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AppRoleDataScopes_TenantId_RoleName",
            table: "AppRoleDataScopes");

        migrationBuilder.AddColumn<string>(
            name: "AccessSnapshot",
            table: "AppUserExcelFiles",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Purpose",
            table: "AppRoleDataScopes",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateIndex(
            name: "IX_AppRoleDataScopes_TenantId_RoleName_Purpose",
            table: "AppRoleDataScopes",
            columns: new[] { "TenantId", "RoleName", "Purpose" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM "AppRoleDataScopes" WHERE "Purpose" <> 0) THEN
                    RAISE EXCEPTION 'Back up and remove employee data scopes before downgrading.';
                END IF;
            END $$;
            """);

        migrationBuilder.DropIndex(
            name: "IX_AppRoleDataScopes_TenantId_RoleName_Purpose",
            table: "AppRoleDataScopes");

        migrationBuilder.DropColumn(
            name: "AccessSnapshot",
            table: "AppUserExcelFiles");

        migrationBuilder.DropColumn(
            name: "Purpose",
            table: "AppRoleDataScopes");

        migrationBuilder.CreateIndex(
            name: "IX_AppRoleDataScopes_TenantId_RoleName",
            table: "AppRoleDataScopes",
            columns: new[] { "TenantId", "RoleName" },
            unique: true);
    }
}
