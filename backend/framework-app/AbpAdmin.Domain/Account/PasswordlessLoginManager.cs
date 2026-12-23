using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using AbpAdmin.RateLimiting;
using Volo.Abp;
using Volo.Abp.Caching;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace AbpAdmin.Account;

public class PasswordlessLoginManager : DomainService
{
    private readonly IdentityUserManager _userManager;
    private readonly IDistributedCache<PasswordlessLoginTokenCacheItem> _passwordlessTokenCache;
    private readonly IOperationRateLimitingChecker _rateLimitingChecker;
    private readonly IAbpDistributedLock _distributedLock;

    public PasswordlessLoginManager(
        IdentityUserManager userManager,
        IDistributedCache<PasswordlessLoginTokenCacheItem> passwordlessTokenCache,
        IOperationRateLimitingChecker rateLimitingChecker,
        IAbpDistributedLock distributedLock)
    {
        _userManager = userManager;
        _passwordlessTokenCache = passwordlessTokenCache;
        _rateLimitingChecker = rateLimitingChecker;
        _distributedLock = distributedLock;
    }

    public virtual string BuildCacheKey(Guid? tenantId, string email)
    {
        return $"{tenantId?.ToString() ?? "host"}:{email.ToUpperInvariant()}";
    }

    public virtual async Task<IdentityUser?> ValidateAndConsumeAsync(string email, string? code, string? magicLinkToken)
    {
        await _rateLimitingChecker.CheckAsync(OperationRateLimitingPolicyNames.EmailVerificationCodeVerify, email);

        var cacheKey = BuildCacheKey(CurrentTenant.Id, email);

        await using var handle = await _distributedLock.TryAcquireAsync(
            $"passwordless-login:{cacheKey}",
            TimeSpan.FromSeconds(10));

        if (handle == null)
        {
            throw new AbpException($"获取无密码登录凭据消费锁超时：{cacheKey}");
        }

        var cacheItem = await _passwordlessTokenCache.GetAsync(cacheKey);

        var isValid = cacheItem != null
                      && cacheItem.ExpiresAt >= Clock.Now
                      && ((!code.IsNullOrWhiteSpace() && FixedTimeEquals(cacheItem.Code, code))
                          || (!magicLinkToken.IsNullOrWhiteSpace() && FixedTimeEquals(cacheItem.MagicLinkToken, magicLinkToken)));

        if (!isValid)
        {
            return null;
        }

        await _passwordlessTokenCache.RemoveAsync(cacheKey);
        await _rateLimitingChecker.ResetAsync(OperationRateLimitingPolicyNames.EmailVerificationCodeVerify, email);

        var user = await _userManager.FindByEmailAsync(email);
        if (user == null || !user.IsActive || await _userManager.IsLockedOutAsync(user))
        {
            return null;
        }

        return user;
    }

    private static bool FixedTimeEquals(string expected, string actual)
    {
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(actual));
    }
}
