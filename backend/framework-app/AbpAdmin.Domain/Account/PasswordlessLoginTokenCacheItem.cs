using System;

namespace AbpAdmin.Account;

[Serializable]
public class PasswordlessLoginTokenCacheItem
{
    public string Email { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string MagicLinkToken { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
