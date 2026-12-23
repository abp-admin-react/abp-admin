using System;

namespace AbpAdmin.Pages.Account;

internal static class ReturnUrlAuthorityGuard
{
    public static (string? Url, string? Hash) Sanitize(string? returnUrl, string? returnUrlHash)
    {
        if (!string.IsNullOrEmpty(returnUrlHash) &&
            (returnUrlHash.Contains('@', StringComparison.Ordinal) ||
             returnUrlHash.Contains("://", StringComparison.Ordinal)))
        {
            returnUrlHash = null;
        }

        if (string.IsNullOrWhiteSpace(returnUrl) ||
            !Uri.TryCreate(returnUrl, UriKind.Absolute, out var uri) ||
            string.IsNullOrEmpty(uri.UserInfo))
        {
            return (returnUrl, returnUrlHash);
        }

        return ("~/", null);
    }
}
