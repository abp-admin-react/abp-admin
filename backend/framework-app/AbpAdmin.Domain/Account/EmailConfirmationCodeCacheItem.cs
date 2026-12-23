using System;

namespace AbpAdmin.Account;

public class EmailConfirmationCodeCacheItem
{
    public string? CodeHash { get; set; }

    public DateTime ExpiresAt { get; set; }

    public bool IsValid(Guid? tenantId, string email, string code, DateTime now)
    {
        return ExpiresAt >= now
               && !string.IsNullOrWhiteSpace(CodeHash)
               && FixedTimeEquals(CodeHash, Hash(code, tenantId, email));
    }

    public static string Hash(string code, Guid? tenantId, string email)
    {
        var payload = $"{tenantId?.ToString() ?? "host"}:{email.ToUpperInvariant()}:{code}";
        return Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(payload)));
    }

    private static bool FixedTimeEquals(string expected, string actual)
    {
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(expected),
            System.Text.Encoding.UTF8.GetBytes(actual));
    }
}
