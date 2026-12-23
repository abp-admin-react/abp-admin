using AbpAdmin.Data;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.TokenGateway.Core;
using AbpAdmin.TokenGateway.Data;
using AbpAdmin.TokenGateway.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Identity;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Encryption;
using Volo.Abp.VirtualFileSystem;

namespace AbpAdmin.TokenGateway;

[DependsOn(typeof(AbpAdminDomainModule), typeof(AbpAdminEntityFrameworkCoreModule), typeof(AbpAspNetCoreMvcModule), typeof(AbpIdentityDomainModule))]
public class AbpAdminTokenGatewayModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var services = context.Services;
        var configuration = services.GetConfiguration();
        services.Configure<TokenGatewayOptions>(configuration.GetSection(TokenGatewayOptions.Section));
        Configure<AbpVirtualFileSystemOptions>(options => options.FileSets.AddEmbedded<AbpAdminTokenGatewayModule>());
        Configure<AbpLocalizationOptions>(options =>
            options.Resources.Add<TokenGatewayResource>("en").AddVirtualJson("/Localization/TokenGateway"));

        services.AddDbContextFactory<TokenGatewayDbContext>((sp, b) =>
            TokenGatewayDbContext.ConfigureNpgsql(b,
                sp.GetRequiredService<IConfiguration>().GetConnectionString(TokenGatewayConsts.ConnectionStringName)
                ?? throw new InvalidOperationException("TokenGateway 需要 ConnectionStrings:Default")));
        services.AddTransient<IAbpAdminDbSchemaMigrator, TokenGatewayDbSchemaMigrator>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IKeyProtector>(sp => new AbpKeyProtector(sp.GetRequiredService<IStringEncryptionService>()));
        services.AddSingleton<ITgUserGate, IdentityUserGate>();
        services.AddSingleton<KeyStore>();
        services.AddSingleton<Wallet>();
        services.AddSingleton<UsageLog>();
        services.AddSingleton<PlanCatalog>();
        services.AddSingleton<OrderBook>();
        services.AddSingleton<ChatBilling>();
        services.AddHttpClient(OneApiUpstream.ClientName);
        services.AddSingleton<IUpstream>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<TokenGatewayOptions>>().Value;
            return o.Upstream.Mode == UpstreamMode.Mock
                ? new MockUpstream()
                : ActivatorUtilities.CreateInstance<OneApiUpstream>(sp);
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        if (!context.ServiceProvider.GetRequiredService<Volo.Abp.IAbpHostEnvironment>().IsDevelopment())
        {
            var pass = context.GetConfiguration()["StringEncryption:DefaultPassPhrase"];
            var abpDefault = new AbpStringEncryptionOptions().DefaultPassPhrase;
            const string composeDevDefault = "dev-only-change-me";
            if (string.IsNullOrWhiteSpace(pass) || pass == abpDefault || pass == composeDevDefault)
            {
                throw new AbpInitializationException(
                    "TokenGateway：非 Development 环境必须显式配置 StringEncryption:DefaultPassPhrase" +
                    "（Configuration/Security.json 或环境变量 StringEncryption__DefaultPassPhrase），" +
                    "否则 hb- Key 以公开默认口令（ABP 常量或仓库 compose 回退值）加密，库泄漏即 Key 全泄。");
            }
        }
        base.OnApplicationInitialization(context);
    }
}
