using AbpAdmin.TextTemplates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.Localization;
using Volo.Abp.TextTemplating;

namespace AbpAdmin.ModuleConfigurators;

internal static class DomainServicesConfigurator
{
    public static void ConfigureDomainServiceReplacements(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Transient<ILanguageProvider, Localization.DbLanguageProvider>());
    }

    public static void ConfigureTextTemplatesAndGdpr(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AbpTextTemplatingOptions>(options =>
        {
            options.ContentContributors.Insert(0, typeof(StoredTemplateContentContributor));
        });

        services.Configure<AbpAdminTextTemplateOptions>(configuration.GetSection(AbpAdminTextTemplateOptions.SectionName));

        services.Configure<Gdpr.AbpAdminGdprOptions>(configuration.GetSection(Gdpr.AbpAdminGdprOptions.SectionName));
        services.Configure<Gdpr.AbpAdminCookieConsentOptions>(configuration.GetSection(Gdpr.AbpAdminCookieConsentOptions.SectionName));
    }
}
