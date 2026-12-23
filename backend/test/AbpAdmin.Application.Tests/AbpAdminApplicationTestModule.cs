using AbpAdmin.Account;
using AbpAdmin.ScheduledJobs;
using AbpAdmin.TextTemplates;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Collections.Generic;
using Volo.Abp.Emailing;
using Volo.Abp.Modularity;
using Volo.Abp.TextTemplating;

namespace AbpAdmin;

[DependsOn(
    typeof(AbpAdminApplicationModule),
    typeof(AbpAdminDomainTestModule)
)]
public class AbpAdminApplicationTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddHttpContextAccessor();

        context.Services.Replace(ServiceDescriptor.Singleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:SelfUrl"] = "https://test.local",
                ["App:SpaUrl"] = "http://test.localhost:8000",
                ["AuthServer:Authority"] = "https://test.local"
            }).Build()));

        context.Services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(
            new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        new IdentityBuilder(typeof(Volo.Abp.Identity.IdentityUser), typeof(Volo.Abp.Identity.IdentityRole), context.Services)
            .AddDefaultTokenProviders();

        Configure<AbpTextTemplatingOptions>(options =>
        {
            options.DefinitionProviders.Add<TestTemplateDefinitionProvider>();
        });

        context.Services.Replace(ServiceDescriptor.Singleton<IEmailSender, RecordingEmailSender>());

        context.Services.Replace(ServiceDescriptor.Singleton<IpRegions.IIpRegionSearcher, IpRegions.StubIpRegionSearcher>());

        context.Services.Replace(ServiceDescriptor.Singleton<IScheduledJobScheduler, RecordingScheduledJobScheduler>());

        context.Services.Replace(ServiceDescriptor.Singleton<EasyAbp.Abp.Aliyun.Common.IAliyunApiRequester, Notifications.RecordingAliyunApiRequester>());
        context.Services.Replace(ServiceDescriptor.Singleton<EasyAbp.Abp.TencentCloud.Common.Requester.ITencentCloudApiRequester, Notifications.RecordingTencentCloudApiRequester>());

        context.Services.AddSingleton<HttpStubs.RecordingConnectTokenHandler>();
        context.Services.AddSingleton<HttpStubs.RecordingTurnstileHandler>();
        context.Services.AddSingleton<HttpStubs.RecordingHttpProbeHandler>();
        context.Services.AddHttpClient(AbpAdminApplicationModule.AuthServerTokenExchangeHttpClient)
            .ConfigurePrimaryHttpMessageHandler(sp => sp.GetRequiredService<HttpStubs.RecordingConnectTokenHandler>());
        context.Services.AddHttpClient(Captcha.TurnstileHttpClients.SiteVerify)
            .ConfigurePrimaryHttpMessageHandler(sp => sp.GetRequiredService<HttpStubs.RecordingTurnstileHandler>());
        context.Services.AddHttpClient(Monitoring.HttpProbeJobHandler.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(sp => sp.GetRequiredService<HttpStubs.RecordingHttpProbeHandler>());
    }
}
