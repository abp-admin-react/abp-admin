using System.Threading.Tasks;
using AbpAdmin.Tenants;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace AbpAdmin.Authorization;

public class HostLoginTenantResolveTests
{
    [Theory]
    [InlineData("/connect/authorize", "?hostLogin=1", true)]
    [InlineData("/connect/authorize", "?hostLogin=1&__tenant=demo", false)]
    [InlineData("/connect/authorize", "?hostLogin=1&hostLogin=1", false)]
    [InlineData("/connect/authorize", "?hostLogin=1&__tenant=", true)]
    [InlineData("/connect/authorize", "?hostLogin=1&__tenant=&__tenant=demo", false)]
    [InlineData("/connect/authorize", "?hostLogin=%201%20", true)]
    [InlineData("/Account/Login", "?__tenant=other&ReturnUrl=/connect/authorize?hostLogin=1", true)]
    [InlineData("/Account/Login", "?ReturnUrl=/connect/authorize?hostLogin=1&ReturnUrl=/other", false)]
    [InlineData("/connect/token", "?hostLogin=1", false)]
    [InlineData("/api/abp/application-configuration", "?hostLogin=1", false)]
    [InlineData("/Account/Login", "?hostLogin=1", false)]
    public void Direct_marker_only_applies_to_the_authorize_request(string path, string query, bool expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Path = path;
        request.QueryString = new QueryString(query);

        Assert.Equal(expected, HostLoginTenantResolveContributor.IsHostLogin(request));
    }

    [Theory]
    [InlineData("/Account/Login", "/connect/authorize?hostLogin=1", true)]
    [InlineData("/Account/TwoFactorVerification", "/connect/authorize?hostLogin=1&state=opaque", true)]
    [InlineData("/Account/Login", "/connect/authorize?hostLogin=1&__tenant=demo", false)]
    [InlineData("/Account/Login", "/connect/authorize-extra?hostLogin=1", false)]
    [InlineData("/Account/Login", "https://example.test/connect/authorize?hostLogin=1", false)]
    [InlineData("/Account/Manage", "/connect/authorize?hostLogin=1", false)]
    [InlineData("/api/abp/application-configuration", "/connect/authorize?hostLogin=1", false)]
    public void Account_pages_only_accept_the_local_authorize_return_url(string path, string returnUrl, bool expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Path = path;
        request.Method = HttpMethods.Post;
        request.QueryString = new QueryString(QueryHelpers.AddQueryString(string.Empty, "returnUrl", returnUrl));

        Assert.Equal(expected, HostLoginTenantResolveContributor.IsHostLogin(request));
    }

    [Theory]
    [InlineData("/connect/authorize", "?hostLogin=1", true, true)]
    [InlineData("/connect/authorize", "?hostLogin=1&__tenant=demo", false, false)]
    [InlineData("/Account/Login", "?ReturnUrl=/admin/connect/authorize?hostLogin=1", true, false)]
    [InlineData("/Account/Login", "?ReturnUrl=/connect/authorize?hostLogin=1", false, false)]
    public async Task Only_host_authorization_clears_the_previous_tenant_cookie(
        string path, string query, bool handled, bool clearCookie)
    {
        var http = new DefaultHttpContext();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(http);
        await using var services = new ServiceCollection()
            .AddSingleton(accessor)
            .Configure<AbpAspNetCoreMultiTenancyOptions>(options => options.TenantKey = "tenant-id")
            .BuildServiceProvider();
        http.RequestServices = services;
        http.Request.PathBase = "/admin";
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(query);
        http.Request.Headers.Cookie = "tenant-id=old; other=kept";
        var context = Substitute.For<ITenantResolveContext, IServiceProviderAccessor>();
        ((IServiceProviderAccessor)context).ServiceProvider.Returns(services);
        context.TenantIdOrName = "old";

        await new HostLoginTenantResolveContributor().ResolveAsync(context);

        Assert.Equal(handled, context.Handled);
        Assert.Equal(handled ? null : "old", context.TenantIdOrName);
        var cookies = http.Response.GetTypedHeaders().SetCookie;
        if (clearCookie)
        {
            var deleted = Assert.Single(cookies);
            Assert.Equal("tenant-id", deleted.Name.Value);
            Assert.True(deleted.Expires < System.DateTimeOffset.UtcNow);
        }
        else
        {
            Assert.Empty(cookies);
        }
    }
}
