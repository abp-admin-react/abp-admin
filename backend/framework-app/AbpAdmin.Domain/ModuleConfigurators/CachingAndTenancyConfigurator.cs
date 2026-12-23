using AbpAdmin.Editions;
using AbpAdmin.MultiTenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.ModuleConfigurators;

internal static class CachingAndTenancyConfigurator
{
    public static void ConfigureMultiTenancyAndCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AbpMultiTenancyOptions>(options =>
        {
            options.IsEnabled = MultiTenancyConsts.IsEnabled;
        });

        var editionCacheOptions = configuration.GetSection(AbpAdminEditionCacheOptions.SectionName)
                                               .Get<AbpAdminEditionCacheOptions>() ?? new AbpAdminEditionCacheOptions();
        services.Configure<AbpAdminEditionCacheOptions>(configuration.GetSection(AbpAdminEditionCacheOptions.SectionName));
        services.Configure<AbpDistributedCacheOptions>(options =>
        {
            var keyPrefix = configuration["DistributedCache:KeyPrefix"];
            if (string.IsNullOrWhiteSpace(keyPrefix))
            {
                keyPrefix = configuration["App:InstanceDiscriminator"]?.Trim();
            }
            if (!string.IsNullOrWhiteSpace(keyPrefix))
            {
                options.KeyPrefix = keyPrefix;
            }

            options.ConfigureCache<TenantConfigurationCacheItem>(new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = editionCacheOptions.AbsoluteExpiration
            });
        });

        services.Configure<AbpDbConnectionOptions>(options =>
        {
            options.Databases.Configure("EasyAbpFileManagement", database =>
            {
                database.IsUsedByTenants = true;
            });
        });

    }
}
