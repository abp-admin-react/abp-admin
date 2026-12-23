using System;

namespace AbpAdmin.Localization;

public static class LanguageCacheKeys
{
    public const string AllLanguages = "AbpAdmin:Languages:All";

    public static string LanguageTexts(Guid? tenantId, string resourceName, string cultureName, string version)
        => $"AbpAdmin:LanguageTexts:{tenantId?.ToString() ?? "host"}:{resourceName}:{cultureName}:v{version}";

    public static string LanguageTextVersion(string resourceName, string cultureName)
        => $"AbpAdmin:LanguageTexts:Version:{resourceName}:{cultureName}";
}
