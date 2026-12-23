using System;
using System.Linq;
using AbpAdmin.OpenIddict;
using AbpAdmin.Permissions;
using AbpAdmin.Http;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.Account;
using Volo.Abp.Identity;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Features;
using Volo.Abp.Modularity;
using Volo.Abp.TenantManagement;
using Volo.Abp.TextTemplating.Scriban;
using Volo.Abp.BlobStoring;
using Volo.Abp.VirtualFileSystem;
using Volo.Abp.BackgroundJobs;
using EasyAbp.Abp.DataDictionary;
using EasyAbp.FileManagement;
using EasyAbp.Abp.SettingUi;
using EasyAbp.NotificationService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp;

namespace AbpAdmin;

[DependsOn(
    typeof(AbpAdminDomainModule),
    typeof(AbpAdminApplicationContractsModule),
    typeof(AbpPermissionManagementApplicationModule),
    typeof(AbpFeatureManagementApplicationModule),
    typeof(AbpIdentityApplicationModule),
    typeof(AbpAccountApplicationModule),
    typeof(AbpTenantManagementApplicationModule),
    typeof(AbpSettingManagementApplicationModule),
    typeof(AbpTextTemplatingScribanModule),
    typeof(AbpBlobStoringModule),
    typeof(AbpVirtualFileSystemModule),
    typeof(AbpBackgroundJobsModule),
    typeof(FileManagementApplicationModule),
    typeof(AbpSettingUiApplicationModule),
    typeof(NotificationServiceApplicationModule)
    )]
public class AbpAdminApplicationModule : AbpModule
{
    public const string AuthServerTokenExchangeHttpClient = "AuthServerTokenExchange";

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddHttpClient("")
            .ConfigurePrimaryHttpMessageHandler(() => SafeHttpUrl.CreateNoRedirectPrimaryHandler());

        context.Services.AddHttpClient(Monitoring.HttpProbeJobHandler.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => SafeHttpUrl.CreateNoRedirectPrimaryHandler());

        context.Services.Configure<FeatureManagementOptions>(options =>
        {
            options.ProviderPolicies[TenantFeatureValueProvider.ProviderName] =
                TenantManagementPermissions.Tenants.ManageFeatures;
            options.ProviderPolicies[EditionFeatureValueProvider.ProviderName] =
                AbpAdminPermissions.Editions.ManageFeatures;
        });

        // 外部约束：OpenIddict 默认使用本项目未定义的 Pro 权限名。修改风险：恢复默认值会阻止客户端授权弹窗读写。
        context.Services.PostConfigure<Volo.Abp.PermissionManagement.PermissionManagementOptions>(options =>
            options.ProviderPolicies["C"] = AbpAdminPermissions.OpenIddict.Applications.ManagePermissions);

        var builder = context.Services.AddHttpClient(AuthServerTokenExchangeHttpClient);
        var configuration = context.Services.GetConfiguration();
        builder.ConfigureHttpClient(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            var authority = configuration["AuthServer:Authority"];
            if (!authority.IsNullOrWhiteSpace())
            {
                client.BaseAddress = new Uri(authority!.TrimEnd('/') + "/");
            }
        });
        if (context.Services.GetSingletonInstance<IAbpHostEnvironment>().IsDevelopment())
        {
            builder.ConfigurePrimaryHttpMessageHandler(() => new System.Net.Http.HttpClientHandler
            {
                ServerCertificateCustomValidationCallback =
                    System.Net.Http.HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
            });
        }

        // 外部约束：EasyAbp 渲染器依赖 IList<IDataDictionaryValueProvider>，默认容器无法像 Autofac 那样自动构造列表。修改风险：移除注册会导致用户导出服务解析失败。
        context.Services.AddTransient<System.Collections.Generic.IList<IDataDictionaryValueProvider>>(sp =>
            sp.GetServices<IDataDictionaryValueProvider>().ToList());

        context.Services.AddHttpRemote(builder =>
        {
            builder.AddHttpDeclarative<IConnectTokenApi>();
            builder.AddHttpContentConverters(() => new HttpAgent.IHttpContentConverter[]
            {
                new HttpRemote.TolerantJsonContentConverter<ConnectTokenEndpointResponse>()
            });
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var loader = context.ServiceProvider.GetRequiredService<IDataDictionaryLoader>();
        var options = context.ServiceProvider
            .GetRequiredService<IOptions<AbpDataDictionaryOptions>>().Value;

        var rules = loader.ScanRules(typeof(AbpAdminApplicationModule).Assembly)
            .Concat(loader.ScanRules(typeof(AbpAdminApplicationContractsModule).Assembly))
            .ToList();

        options.Rules.AddRange(rules);

        context.ServiceProvider
            .GetRequiredService<ILogger<AbpAdminApplicationModule>>()
            .LogInformation("DataDictionary: registered {Count} render rules.", rules.Count);
    }
}
