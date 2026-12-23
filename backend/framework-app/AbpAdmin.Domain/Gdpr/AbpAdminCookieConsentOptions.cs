using System;

namespace AbpAdmin.Gdpr;

public class AbpAdminCookieConsentOptions
{
    public const string SectionName = "CookieConsent";

    public bool IsEnabled { get; set; }

    public string? CookiePolicyUrl { get; set; }

    public string? PrivacyPolicyUrl { get; set; }

    public TimeSpan Expiration { get; set; } = TimeSpan.FromDays(180);
}
