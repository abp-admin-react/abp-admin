using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AbpAdmin.Migrations;

/// <inheritdoc />
public partial class _20261222093225_UpgradeAbp11 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_EasyAbpFileManagementFiles_ParentId_OwnerUserId_FileContain~",
            table: "EasyAbpFileManagementFiles");

        migrationBuilder.CreateIndex(
            name: "IX_EasyAbpFileManagementFiles_ParentId_OwnerUserId_FileContain~",
            table: "EasyAbpFileManagementFiles",
            columns: new[] { "ParentId", "OwnerUserId", "FileContainerName", "FileType", "FileName" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_EasyAbpFileManagementFiles_ParentId_OwnerUserId_FileContain~",
            table: "EasyAbpFileManagementFiles");

        migrationBuilder.CreateIndex(
            name: "IX_EasyAbpFileManagementFiles_ParentId_OwnerUserId_FileContain~",
            table: "EasyAbpFileManagementFiles",
            columns: new[] { "ParentId", "OwnerUserId", "FileContainerName", "FileName" });
    }
}
