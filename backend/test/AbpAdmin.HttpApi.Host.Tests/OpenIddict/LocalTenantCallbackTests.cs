using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Volo.Abp.OpenIddict.WildcardDomains;
using Xunit;

namespace AbpAdmin.OpenIddict;

public class LocalTenantCallbackTests
{
    [Theory]
    [InlineData("http://localhost:18632/", "http://{0}.localhost:18632")]
    [InlineData("https://localhost:19443", "https://{0}.localhost:19443")]
    [InlineData("https://localhost", "https://{0}.localhost")]
    [InlineData("http://127.0.0.1:8100", "http://{0}.localhost:8100")]
    public void Opted_in_local_stack_uses_the_SPA_scheme_and_port(string root, string expected)
    {
        var options = Configure(root);
        options.EnableWildcardDomainSupport.ShouldBeTrue();
        options.WildcardDomainsFormat.ShouldBe([expected, expected + "/user/callback", expected + "/user/login"]);
    }

    [Theory]
    [InlineData("https://portal.example.org")]
    [InlineData("http://localhost.example.org:18632")]
    [InlineData("http://user@localhost:18632")]
    [InlineData("http://localhost:18632/nested")]
    [InlineData("ftp://localhost:18632")]
    [InlineData(null)]
    public void Invalid_or_external_origin_keeps_wildcards_disabled(string? root)
    {
        var options = Configure(root);
        options.EnableWildcardDomainSupport.ShouldBeFalse();
        options.WildcardDomainsFormat.ShouldBeEmpty();
    }

    [Fact]
    public void Production_requires_opt_in_and_development_keeps_its_configured_tenant_template()
    {
        Configure("http://localhost:8100", enabled: false).WildcardDomainsFormat.ShouldBeEmpty();
        Configure("http://localhost:8100", enabled: false, development: true)
            .WildcardDomainsFormat.ShouldContain("http://{0}.localhost:8000/user/callback");
    }

    private static AbpOpenIddictWildcardDomainOptions Configure(string? root, bool enabled = true, bool development = false)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OpenIddict:Applications:AbpAdmin_App:RootUrl"] = root,
            ["App:SpaUrl"] = "http://{0}.localhost:8000",
            ["App:EnableWildcardDomainSupport"] = enabled.ToString()
        }).Build();
        var options = new AbpOpenIddictWildcardDomainOptions();
        AbpAdminHttpApiHostModule.ConfigureLocalTenantCallbacks(options, config, development);
        return options;
    }
}
