using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using AbpAdmin.Captcha;
using HttpAgent;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AbpAdmin.Logging;

public class OutboundHttpProfilerTests
{
    [Theory]
    [InlineData("Development", null, 0)]
    [InlineData("Development", "false", 0)]
    [InlineData("Development", "true", 1)]
    [InlineData("Production", "false", 0)]
    [InlineData("Production", "true", 0)]
    [InlineData("Staging", "true", 0)]
    public async Task Only_explicit_development_diagnostics_should_register_one_profiler(
        string environment, string? setting, int expected)
    {
        var builder = await HostUnderTest.CreateBuilderAsync(new Dictionary<string, string?>
        {
            ["HttpRemote:Profiler"] = setting,
            ["AuthServer:UseDevelopmentCertificates"] = "true",
            ["Redis:IsEnabled"] = "false"
        }, environmentName: environment);
        await using var services = builder.Services.BuildServiceProvider();
        var factory = services.GetRequiredService<IHttpMessageHandlerFactory>();

        var clients = new Dictionary<string, int>
        {
            [string.Empty] = expected,
            ["health-checks"] = expected,
            [TurnstileHttpClients.SiteVerify] = expected,
            [AbpAdminApplicationModule.AuthServerTokenExchangeHttpClient] = expected,
            ["collection-chain"] = 0,
            ["collection-provider-probe"] = 0,
            ["collection-deposit-scan"] = 0
        };
        foreach (var (name, expectedCount) in clients)
        {
            var count = 0;
            var handler = factory.CreateHandler(name);
            while (handler is DelegatingHandler current)
            {
                if (current is ProfilerDelegatingHandler)
                    count++;
                handler = current.InnerHandler;
            }
            count.ShouldBe(expectedCount, $"HttpClient '{name}'");
        }
    }
}
