using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement.Identity;
using Volo.Abp.SettingManagement;
using Volo.Abp.BlobStoring.Database;
using Volo.Abp.Caching;
using Volo.Abp.AuditLogging;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Emailing;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.Localization;
using Volo.Abp.OpenIddict;
using Volo.Abp.PermissionManagement.OpenIddict;
using Volo.Abp.TenantManagement;
using AbpAdmin.ClientErrors;
using AbpAdmin.Localization;
using AbpAdmin.RateLimiting;
using AbpAdmin.ModuleConfigurators;
using AbpAdmin.ScheduledJobs;
using EasyAbp.Abp.Aliyun.Sms;
using EasyAbp.Abp.DataDictionary;
using EasyAbp.Abp.TencentCloud.Sms;
using EasyAbp.FileManagement;
using EasyAbp.Abp.SettingUi;
using EasyAbp.NotificationService;
using EasyAbp.NotificationService.Provider.Mailing;
using EasyAbp.NotificationService.Provider.Sms;
using Volo.Abp.Imaging;
using Volo.Abp.MailKit;
using Volo.Abp.Timing;

namespace AbpAdmin;

[DependsOn(
    typeof(AbpAdminDomainSharedModule),
    typeof(AbpAuditLoggingDomainModule),
    typeof(AbpCachingModule),
    typeof(AbpBackgroundJobsDomainModule),
    typeof(AbpFeatureManagementDomainModule),
    typeof(AbpPermissionManagementDomainIdentityModule),
    typeof(AbpPermissionManagementDomainOpenIddictModule),
    typeof(AbpSettingManagementDomainModule),
    typeof(AbpEmailingModule),
    typeof(AbpIdentityDomainModule),
    typeof(AbpOpenIddictDomainModule),
    typeof(AbpTenantManagementDomainModule),
    typeof(BlobStoringDatabaseDomainModule),
    typeof(FileManagementDomainModule),
    typeof(AbpDataDictionaryDomainModule),
    typeof(AbpSettingUiDomainModule),
    typeof(AbpImagingSkiaSharpModule),
    typeof(NotificationServiceDomainModule),
    typeof(NotificationServiceProviderMailingModule),
    typeof(NotificationServiceProviderSmsModule),
    typeof(AbpMailKitModule),
    typeof(AbpTencentCloudSmsModule),
    typeof(AbpAliyunSmsModule))]
public class AbpAdminDomainModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.OnRegistered(OperationRateLimitingInterceptorRegistrar.RegisterIfNeeded);
        context.Services.OnRegistered(RateLimiting.PreventDuplicateSubmitInterceptorRegistrar.RegisterIfNeeded);
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        PostConfigure<Volo.Abp.Data.AbpDataSeedOptions>(options =>
        {
            var contributors = options.Contributors;
            contributors.Remove(typeof(Volo.Abp.PermissionManagement.PermissionDataSeedContributor));
            contributors.Remove(typeof(Identity.AbpAdminPermissionDataSeedContributor));
            var index = contributors.IndexOf(typeof(IdentityDataSeedContributor));
            if (index >= 0)
                contributors[index] = typeof(Identity.AbpAdminPermissionDataSeedContributor);
        });
        var services = context.Services;
        var configuration = services.GetConfiguration();

        Configure<AbpClockOptions>(options =>
        {
            options.Kind = DateTimeKind.Utc;
        });

        services.ConfigureMultiTenancyAndCaching(configuration);
        services.ConfigureFileManagement(configuration);
        services.ConfigureBlobStoring(configuration);
        services.ConfigureDomainServiceReplacements();
        services.ConfigureTextTemplatesAndGdpr(configuration);
        services.ConfigureImaging(configuration);
        services.ConfigureOperationRateLimiting(configuration);
        services.ConfigureNotificationChannels(configuration);
        services.ConfigureSmsResolvers();
        services.ConfigureOutboundHttpRemote();

        // 外部约束：腾讯云短信使用命名客户端，默认客户端的重定向策略对它无效。修改风险：未在包模块之后禁用重定向会让签名请求转发到未经校验的内网地址。
        services.AddHttpClient("DefaultTencentCloud")
            .ConfigurePrimaryHttpMessageHandler(() => Http.SafeHttpUrl.CreateNoRedirectPrimaryHandler());

        services.AddSingleton<ScheduledJobWorkerHandlerRegistryDecorator>();
        services.Replace(ServiceDescriptor.Singleton<IDynamicBackgroundWorkerHandlerRegistry>(
            sp => sp.GetRequiredService<ScheduledJobWorkerHandlerRegistryDecorator>()));
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        context.ServiceProvider.GetRequiredService<Modules.DeploymentModuleRegistry>();
        var imagingOptions = context.ServiceProvider.GetRequiredService<IOptions<Imaging.AbpAdminImagingOptions>>().Value;
        var unrecognizable = Imaging.FileSignaturesImageContentValidator
            .GetUnrecognizableExtensions(imagingOptions.AvatarAllowedExtensions);
        if (unrecognizable.Count > 0)
        {
            throw new AbpInitializationException(
                $"Imaging:AvatarAllowedExtensions 里存在不能被 FileSignatures 识别的扩展名：" +
                $"{string.Join(", ", unrecognizable)}。请修正白名单或在 FileSignaturesImageContentValidator 补格式映射。");
        }

        var rateLimitingOptions = context.ServiceProvider.GetRequiredService<IOptions<AbpAdminOperationRateLimitingOptions>>().Value;
        foreach (var (policyName, policy) in rateLimitingOptions.Policies)
        {
            foreach (var rule in policy.Rules)
            {
                if (rule.PartitionType == OperationRateLimitingPartitionType.Custom)
                {
                    if (rule.PartitionResolverName == null)
                    {
                        throw new AbpException($"操作限流策略 '{policyName}' 的规则 PartitionType 为 Custom 但 PartitionResolverName 为空。");
                    }
                    if (!rateLimitingOptions.PartitionKeyResolvers.ContainsKey(rule.PartitionResolverName))
                    {
                        throw new AbpException($"操作限流策略 '{policyName}' 引用了未注册的具名分区解析器 '{rule.PartitionResolverName}'。请在 AbpAdminOperationRateLimitingOptions 中通过 AddPartitionKeyResolver 注册。");
                    }
                }
            }
        }

        var localizationOptions = context.ServiceProvider.GetRequiredService<IOptions<AbpLocalizationOptions>>().Value;
        var rootServiceProvider = context.ServiceProvider.GetRequiredService<IAbpApplication>().ServiceProvider;
        var currentTenant = context.ServiceProvider.GetRequiredService<ICurrentTenant>();

        foreach (var resource in localizationOptions.Resources.Values)
        {
            if (resource is LocalizationResource localizationResource
                && typeof(IClientStaticResource).IsAssignableFrom(localizationResource.ResourceType))
            {
                for (var i = resource.Contributors.Count - 1; i >= 0; i--)
                {
                    if (resource.Contributors[i] is DbLocalizationResourceContributor)
                    {
                        resource.Contributors.RemoveAt(i);
                    }
                }

                continue;
            }

            resource.Contributors.Add(new DbLocalizationResourceContributor(rootServiceProvider, currentTenant));
        }

    }
}
