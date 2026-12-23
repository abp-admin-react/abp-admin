using System;

namespace AbpAdmin.TextTemplates;

public class AbpAdminTextTemplateOptions
{
    public const string SectionName = "TextTemplating";

    public TimeSpan ContentCacheSlidingExpiration { get; set; } = TimeSpan.FromHours(1);

    public bool SaveStaticTemplatesToDatabase { get; set; } = true;
}
