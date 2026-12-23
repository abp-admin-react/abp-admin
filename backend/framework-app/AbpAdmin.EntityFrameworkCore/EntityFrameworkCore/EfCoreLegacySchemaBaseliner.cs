using System;
using System.Data;
using System.Data.Common;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AbpAdmin.EntityFrameworkCore;

public static class EfCoreLegacySchemaBaseliner
{
    public const string FrameworkHistoryTable = "__EFMigrationsHistory";
    public const string FrameworkSentinelTable = "AbpUsers";
    public const string FrameworkInitialMigrationId = "20261007125402_Initial";

    public static async Task StampIfNeededAsync(
        DbConnection connection,
        ILogger logger,
        string historyTableName,
        string constraintName,
        string initialMigrationId,
        string baselineProductVersion,
        string sentinelTableName)
    {
        if (connection is not NpgsqlConnection npgsqlConnection)
        {
            throw new NotSupportedException(
                $"存量库哨兵探测不支持提供程序 {connection.GetType().Name}（仅 Npgsql——" +
                "本工程迁移已收敛 PostgreSQL 单提供程序）。");
        }

        var wasOpen = connection.State == ConnectionState.Open;
        if (!wasOpen)
        {
            await connection.OpenAsync();
        }

        try
        {
            using var identifiers = new NpgsqlCommandBuilder();
            var historyTable = identifiers.QuoteIdentifier(historyTableName);
            var initialRecorded = false;
            if (await TableExistsAsync(npgsqlConnection, historyTable))
            {
                await using var check = new NpgsqlCommand(
                    $"SELECT 1 FROM {historyTable} WHERE \"MigrationId\" = $1 LIMIT 1",
                    npgsqlConnection);
                check.Parameters.AddWithValue(initialMigrationId);
                initialRecorded = await check.ExecuteScalarAsync() is not null;
            }

            var sentinelExists = await TableExistsAsync(npgsqlConnection, identifiers.QuoteIdentifier(sentinelTableName));
            if (Decide(initialRecorded, sentinelExists) != BaselineDecision.StampBaseline)
            {
                return;
            }

            await CreateHistoryTableIfAbsentAsync(npgsqlConnection, historyTable, identifiers.QuoteIdentifier(constraintName));

            await using var stamp = new NpgsqlCommand(
                $"""
                INSERT INTO {historyTable} ("MigrationId", "ProductVersion")
                VALUES ($1, $2) ON CONFLICT ("MigrationId") DO NOTHING;
                """,
                npgsqlConnection);
            stamp.Parameters.AddWithValue(initialMigrationId);
            stamp.Parameters.AddWithValue(baselineProductVersion);
            await stamp.ExecuteNonQueryAsync();

            logger.LogWarning(
                "检测到存量库（{Sentinel} 表存在但 {History} 无 {Initial} 记账，schema 建于迁移机制引入前），" +
                "已自动打戳 baseline：{Initial}@{Version}。后续迁移将正常增量应用。" +
                "建议运维一次性执行 pg_dump --schema-only 与 dotnet ef migrations script 比对确认无漂移。",
                sentinelTableName, historyTableName, initialMigrationId,
                initialMigrationId, baselineProductVersion);
        }
        finally
        {
            if (!wasOpen)
            {
                await connection.CloseAsync();
            }
        }
    }

    public static BaselineDecision Decide(bool initialRecorded, bool sentinelExists)
    {
        if (initialRecorded)
        {
            return BaselineDecision.SkipAlreadyRecorded;
        }

        return sentinelExists ? BaselineDecision.StampBaseline : BaselineDecision.FreshDatabase;
    }

    private static async Task CreateHistoryTableIfAbsentAsync(
        NpgsqlConnection connection, string quotedHistoryTable, string quotedConstraint)
    {
        try
        {
            await using var createHistory = new NpgsqlCommand(
                $"""
                CREATE TABLE IF NOT EXISTS {quotedHistoryTable} (
                    "MigrationId" character varying(150) NOT NULL,
                    "ProductVersion" character varying(32) NOT NULL,
                    CONSTRAINT {quotedConstraint} PRIMARY KEY ("MigrationId")
                );
                """,
                connection);
            await createHistory.ExecuteNonQueryAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == "42P07")
        {
        }
    }

    private static async Task<bool> TableExistsAsync(NpgsqlConnection connection, string quotedTableName)
    {
        await using var command = new NpgsqlCommand(
            "SELECT to_regclass($1) IS NOT NULL",
            connection);
        command.Parameters.AddWithValue(quotedTableName);
        return await command.ExecuteScalarAsync() is true;
    }
}

public enum BaselineDecision
{
    SkipAlreadyRecorded,
    FreshDatabase,
    StampBaseline,
}
