using AbpAdmin.Captcha;
using HttpAgent;
using HttpAgent.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;

namespace AbpAdmin.ModuleConfigurators;

internal static class HttpRemoteConfigurator
{
    public static void ConfigureOutboundHttpRemote(this IServiceCollection services)
    {
        services.AddHttpClient(TurnstileHttpClients.SiteVerify);

        if (services.GetSingletonInstance<IAbpHostEnvironment>().IsDevelopment() &&
            services.GetConfiguration().GetValue<bool>("HttpRemote:Profiler"))
        {
            services.ConfigureHttpClientDefaults(client => client.AddProfilerDelegatingHandler());
        }

        services.AddHttpRemote(builder =>
        {
            builder.AddHttpDeclarative<ITurnstileSiteVerifyApi>();
            builder.AddHttpContentConverters(() => new IHttpContentConverter[]
            {
                new HttpRemote.TolerantJsonContentConverter<TurnstileVerifyResponse>()
            });
        });
    }
}
