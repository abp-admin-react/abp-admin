using System;

namespace AbpAdmin.Gdpr;

public class AbpAdminGdprOptions
{
    public const string SectionName = "Gdpr";

    public TimeSpan RequestTimeInterval { get; set; } = TimeSpan.FromDays(1);

    public TimeSpan MinutesForDataPreparation { get; set; } = TimeSpan.FromMinutes(60);

    public int RetentionDays { get; set; } = 30;

    public TimeSpan DownloadTokenExpiration { get; set; } = TimeSpan.FromMinutes(60);
}
