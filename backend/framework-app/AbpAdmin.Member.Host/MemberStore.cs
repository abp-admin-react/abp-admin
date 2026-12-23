using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace AbpAdmin.Member.Host;

internal sealed record MemberProfile(Guid Id, string Email, string Nickname);
internal sealed record MemberSession(Guid Id, MemberProfile Profile);
internal sealed record MemberSite(Guid? TenantId);

internal sealed class MemberStore(NpgsqlDataSource source, MemberSite site, PasswordHasher<string> hasher)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);
    private readonly string _missingHash = hasher.HashPassword("", Guid.NewGuid().ToString());
    internal static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, params object[] values)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
        return command;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken token,
        params object[] values)
    {
        await using var command = Command(connection, sql, values);
        await command.ExecuteNonQueryAsync(token);
    }

    internal async Task<bool> SiteEnabledAsync(CancellationToken token)
    {
        await using var command = source.CreateCommand("""
            SELECT "Enabled" FROM "MemberScope"
            WHERE "TenantId" IS NOT DISTINCT FROM $1::uuid
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = (object?)site.TenantId ?? DBNull.Value });
        return await command.ExecuteScalarAsync(token) is true;
    }

    internal async Task VerifyRoleAsync()
    {
        await using var command = source.CreateCommand("""
            SELECT current_schema() = current_user
               AND NOT has_schema_privilege(current_user, current_schema(), 'CREATE')
               AND NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = current_user AND
                   (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls))
               AND NOT EXISTS (SELECT FROM pg_catalog.pg_auth_members WHERE member = current_user::regrole)
               AND NOT EXISTS (
                   SELECT FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON c.relnamespace = n.oid
                   WHERE c.relkind IN ('r','p','v','m','f') AND (
                       (n.nspname = 'public' AND c.relname ~ '^(App|Abp)') OR
                       (n.nspname <> current_schema() AND n.nspname ~ '^abp_member(_[a-z0-9]+)?$'))
                   AND (has_any_column_privilege(current_user, c.oid, 'SELECT,INSERT,UPDATE,REFERENCES')
                       OR has_table_privilege(current_user, c.oid, 'DELETE,TRUNCATE,TRIGGER')))
               AND NOT has_any_column_privilege(current_user, '"AppMembers"', 'UPDATE')
               AND NOT has_table_privilege(current_user, '"AppMembers"', 'DELETE')
            """);
        if (await command.ExecuteScalarAsync() is not true || !await SiteEnabledAsync(CancellationToken.None))
            throw new InvalidOperationException("A dedicated member database login and a matching, active site are required.");
    }

    internal async Task<MemberSession?> FindSessionAsync(Guid id, Guid memberId, CancellationToken token)
    {
        await using var command = source.CreateCommand("""
            SELECT m."Email", m."Nickname" FROM "AppMemberSessions" s
            JOIN "AppMembers" m ON m."Id" = s."MemberId" AND m."Version" = s."MemberVersion"
            WHERE s."Id" = $1 AND m."Id" = $2 AND m."IsEnabled" AND s."ExpiresAt" > now()
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = id });
        command.Parameters.Add(new NpgsqlParameter { Value = memberId });
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? new(id, new(memberId, reader.GetString(0), reader.GetString(1))) : null;
    }

    internal async Task<Guid?> RegisterAsync(string email, string nickname, string password, CancellationToken token)
    {
        var id = Guid.NewGuid();
        var hash = hasher.HashPassword(email, password);
        await using var connection = await source.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        try
        {
            await ExecuteAsync(connection, """
                INSERT INTO "AppMembers"
                ("Id","TenantId","Email","NormalizedEmail","Nickname","IsEnabled","CreationTime","Version")
                VALUES ($1,$2::uuid,$3,$4,$5,true,now() AT TIME ZONE 'UTC',$6)
                """, token, id, (object?)site.TenantId ?? DBNull.Value, email, email.ToUpperInvariant(), nickname, Guid.NewGuid());
            await ExecuteAsync(connection, """
                INSERT INTO "AppMemberCredentials" ("MemberId","PasswordHash") VALUES ($1,$2)
                """, token, id, hash);
            await transaction.CommitAsync(token);
            return id;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return null;
        }
    }

    internal async Task<(Guid Session, Guid Member, DateTimeOffset Expires)?> LoginAsync(
        string email, string password, CancellationToken token)
    {
        await using var connection = await source.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        var account = await CheckPasswordAsync(connection, email, password, token);
        if (account == null)
        {
            await transaction.CommitAsync(token);
            return null;
        }

        var (memberId, version) = account.Value;
        var sessionId = Guid.NewGuid();
        var expires = DateTimeOffset.UtcNow.Add(Lifetime);
        await ExecuteAsync(connection, """
            DELETE FROM "AppMemberSessions" WHERE "ExpiresAt" <= now()
            """, token);
        await ExecuteAsync(connection, """
            INSERT INTO "AppMemberSessions" ("Id","MemberId","MemberVersion","ExpiresAt") VALUES ($1,$2,$3,$4)
            """, token, sessionId, memberId, version, expires);
        await transaction.CommitAsync(token);
        return (sessionId, memberId, expires);
    }

    private async Task<(Guid Id, Guid Version)?> CheckPasswordAsync(NpgsqlConnection connection,
        string email, string password, CancellationToken token)
    {
        await using var lookup = Command(connection, """
            SELECT m."Id", m."Version", c."PasswordHash", m."IsEnabled",
                   c."LockoutUntil" IS NOT NULL AND c."LockoutUntil" > now()
            FROM "AppMembers" m JOIN "AppMemberCredentials" c ON c."MemberId" = m."Id"
            WHERE m."NormalizedEmail" = $1 FOR UPDATE OF c
            """, email.ToUpperInvariant());
        Guid id, version;
        string hash;
        await using (var reader = await lookup.ExecuteReaderAsync(token))
        {
            if (!await reader.ReadAsync(token) || !reader.GetBoolean(3) || reader.GetBoolean(4))
            {
                hasher.VerifyHashedPassword(email, _missingHash, password);
                return null;
            }
            id = reader.GetGuid(0);
            version = reader.GetGuid(1);
            hash = reader.GetString(2);
        }
        var result = hasher.VerifyHashedPassword(email, hash, password);
        if (result == PasswordVerificationResult.Failed)
        {
            await ExecuteAsync(connection, """
                UPDATE "AppMemberCredentials" SET
                    "LockoutUntil" = CASE WHEN "FailedCount" >= 4 THEN now() + interval '15 minutes' END,
                    "FailedCount" = CASE WHEN "FailedCount" >= 4 THEN 0 ELSE "FailedCount" + 1 END
                WHERE "MemberId" = $1
                """, token, id);
            return null;
        }
        var updated = result == PasswordVerificationResult.SuccessRehashNeeded ? hasher.HashPassword(email, password) : hash;
        await ExecuteAsync(connection, """
            UPDATE "AppMemberCredentials" SET "FailedCount" = 0, "LockoutUntil" = NULL, "PasswordHash" = $2
            WHERE "MemberId" = $1
            """, token, id, updated);
        return (id, version);
    }

    internal async Task<bool> ConfirmAsync(MemberSession session, string password, string? newPassword,
        string? digest, CancellationToken token)
    {
        var id = session.Profile.Id;
        await using var connection = await source.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        var verified = await CheckPasswordAsync(connection, session.Profile.Email, password, token);
        await using var current = Command(connection, """
            SELECT 1 FROM "AppMemberSessions" WHERE "Id" = $1 AND "MemberId" = $2
                AND "MemberVersion" = $3 AND "ExpiresAt" > now()
            """, session.Id, id, verified?.Version ?? Guid.Empty);
        if (verified == null || verified.Value.Id != id || await current.ExecuteScalarAsync(token) == null)
        {
            await transaction.CommitAsync(token);
            return false;
        }

        await DeleteCodeAsync(connection, id, token);
        if (newPassword != null)
        {
            await ExecuteAsync(connection, """
                UPDATE "AppMemberCredentials" SET "PasswordHash" = $2 WHERE "MemberId" = $1
                """, token, id, hasher.HashPassword(session.Profile.Email, newPassword));
            await ExecuteAsync(connection, """
                DELETE FROM "AppMemberSessions" WHERE "MemberId" = $1
                """, token, id);
        }
        else
        {
            await ExecuteAsync(connection, """
                INSERT INTO "AppMemberLinkChallenges" ("Id","TenantId","Digest","MemberVersion","ExpiresAt")
                VALUES ($1,$2::uuid,$3,$4,(now() + $5) AT TIME ZONE 'UTC')
                """, token, id, (object?)site.TenantId ?? DBNull.Value, digest!, verified.Value.Version, CodeLifetime);
        }
        await transaction.CommitAsync(token);
        return true;
    }

    private static Task DeleteCodeAsync(NpgsqlConnection connection, Guid memberId, CancellationToken token) =>
        ExecuteAsync(connection, """DELETE FROM "AppMemberLinkChallenges" WHERE "Id" = $1""", token, memberId);

    internal async Task LogoutAsync(MemberSession session, CancellationToken token)
    {
        await using var connection = await source.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        await ExecuteAsync(connection, """
            SELECT 1 FROM "AppMemberCredentials" WHERE "MemberId" = $1 FOR UPDATE
            """, token, session.Profile.Id);
        await ExecuteAsync(connection, """
            DELETE FROM "AppMemberSessions" WHERE "Id" = $1 AND "MemberId" = $2
            """, token, session.Id, session.Profile.Id);
        await DeleteCodeAsync(connection, session.Profile.Id, token);
        await transaction.CommitAsync(token);
    }
}
