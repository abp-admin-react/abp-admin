using System;

namespace AbpAdmin.Editions;

public class AbpAdminEditionCacheOptions
{
    public const string SectionName = "AbpAdmin:EditionCache";

    public TimeSpan AbsoluteExpiration { get; set; } = TimeSpan.FromHours(1);
}
