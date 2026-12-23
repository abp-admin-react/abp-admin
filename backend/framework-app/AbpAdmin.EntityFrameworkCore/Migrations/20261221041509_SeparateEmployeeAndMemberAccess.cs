using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AbpAdmin.Migrations
{
    /// <inheritdoc />
    public partial class SeparateEmployeeAndMemberAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Nickname = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppMembers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AppEmployeeAccess",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "boolean", nullable: false),
                    SessionVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppEmployeeAccess", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppEmployeeAccess_AbpUsers_Id",
                        column: x => x.Id,
                        principalTable: "AbpUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AppEmployeeAccess_AppMembers_MemberId",
                        column: x => x.MemberId,
                        principalTable: "AppMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AppMemberLinkChallenges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MemberVersion = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppMemberLinkChallenges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppMemberLinkChallenges_AppMembers_Id",
                        column: x => x.Id,
                        principalTable: "AppMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppEmployeeAccess_MemberId",
                table: "AppEmployeeAccess",
                column: "MemberId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppEmployeeAccess_TenantId",
                table: "AppEmployeeAccess",
                column: "TenantId",
                unique: true,
                filter: "\"IsBuiltIn\"")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_AppMemberLinkChallenges_Digest",
                table: "AppMemberLinkChallenges",
                column: "Digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppMembers_TenantId_NormalizedEmail",
                table: "AppMembers",
                columns: new[] { "TenantId", "NormalizedEmail" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.Sql("""
                CREATE TABLE "AppMemberCredentials" (
                    "MemberId" uuid PRIMARY KEY REFERENCES "AppMembers"("Id") ON DELETE CASCADE,
                    "PasswordHash" text NOT NULL,
                    "FailedCount" integer NOT NULL DEFAULT 0,
                    "LockoutUntil" timestamptz
                );
                CREATE TABLE "AppMemberSessions" (
                    "Id" uuid PRIMARY KEY,
                    "MemberId" uuid NOT NULL REFERENCES "AppMembers"("Id") ON DELETE CASCADE,
                    "MemberVersion" uuid NOT NULL,
                    "ExpiresAt" timestamptz NOT NULL
                );
                CREATE INDEX "IX_AppMemberSessions_MemberId" ON "AppMemberSessions" ("MemberId");
                CREATE INDEX "IX_AppMemberSessions_ExpiresAt" ON "AppMemberSessions" ("ExpiresAt");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AppMemberSessions");
            migrationBuilder.DropTable(name: "AppMemberCredentials");
            migrationBuilder.DropTable(
                name: "AppEmployeeAccess");

            migrationBuilder.DropTable(
                name: "AppMemberLinkChallenges");

            migrationBuilder.DropTable(
                name: "AppMembers");
        }
    }
}
