using System.Security.Cryptography;
using System.Text;
using AbpAdmin.TokenGateway.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Volo.Abp.Security.Encryption;

namespace AbpAdmin.TokenGateway.Core;

public interface IKeyProtector
{
    string Protect(string plain);
    string Unprotect(string cipher);
}

public sealed class AbpKeyProtector(IStringEncryptionService enc) : IKeyProtector
{
    public string Protect(string plain) => enc.Encrypt(plain)!;
    public string Unprotect(string cipher) => enc.Decrypt(cipher)!;
}

public class KeyStore(IDbContextFactory<TokenGatewayDbContext> dbf, TimeProvider clock, IKeyProtector protector, IOptions<TokenGatewayOptions> options, ITgUserGate userGate)
{
    public async Task<string> IssueOrReuseKeyAsync(Guid userId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var row = await db.ApiKeys.AsNoTracking().FirstOrDefaultAsync(k => k.UserId == userId);
        if (row is not null) return protector.Unprotect(row.KeyCipher);

        var key = "hb-" + Random(24);
        db.ApiKeys.Add(new TgApiKey { UserId = userId, KeyHash = Hash(key), KeyCipher = protector.Protect(key), CreatedAt = Now() });
        try
        {
            await db.SaveChangesAsync();
            return key;
        }
        catch (DbUpdateException)
        {
            await using var db2 = await dbf.CreateDbContextAsync();
            var other = await db2.ApiKeys.AsNoTracking().FirstAsync(k => k.UserId == userId);
            return protector.Unprotect(other.KeyCipher);
        }
    }

    public async Task RevokeKeyAsync(Guid userId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        await db.ApiKeys.Where(k => k.UserId == userId).ExecuteDeleteAsync();
    }

    public async Task RevokeSessionsAsync(Guid userId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        await db.Sessions.Where(x => x.UserId == userId).ExecuteDeleteAsync();
    }

    public async Task<(string Token, DateTimeOffset ExpiresAt)> IssueSessionAsync(Guid userId)
    {
        var token = "hbs-" + Random(24);
        var now = Now();
        var exp = now.AddHours(options.Value.SessionHours);
        await using var db = await dbf.CreateDbContextAsync();
        await db.Sessions.Where(x => x.ExpiresAt < now).ExecuteDeleteAsync();
        db.Sessions.Add(new TgSession { TokenHash = Hash(token), UserId = userId, ExpiresAt = exp });
        await db.SaveChangesAsync();
        return (token, new DateTimeOffset(exp, TimeSpan.Zero));
    }

    public async Task<Guid> ResolveAsync(string? bearer, bool allowSession)
    {
        if (string.IsNullOrWhiteSpace(bearer)) throw GatewayException.InvalidKey();
        bearer = bearer.Trim();
        var h = Hash(bearer);
        await using var db = await dbf.CreateDbContextAsync();
        if (bearer.StartsWith("hb-", StringComparison.Ordinal))
        {
            var k = await db.ApiKeys.AsNoTracking().Where(x => x.KeyHash == h).Select(x => (Guid?)x.UserId).FirstOrDefaultAsync();
            if (k is { } u) return await CheckedAsync(u);
        }
        else if (allowSession && bearer.StartsWith("hbs-", StringComparison.Ordinal))
        {
            var now = Now();
            var s = await db.Sessions.AsNoTracking().Where(x => x.TokenHash == h && x.ExpiresAt > now).Select(x => (Guid?)x.UserId).FirstOrDefaultAsync();
            if (s is { } u) return await CheckedAsync(u);
        }
        throw GatewayException.InvalidKey();
    }

    private async Task<Guid> CheckedAsync(Guid userId)
    {
        if (!await userGate.IsUsableAsync(userId))
        {
            throw GatewayException.InvalidKey();
        }

        return userId;
    }

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;
    private static string Random(int bytes) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes)).ToLowerInvariant();
    internal static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
