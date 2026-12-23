using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Tenants;

internal sealed class HostLoginTenantResolveContributor : TenantResolveContributorBase
{
    private const string AuthorizePath = "/connect/authorize";
    private const string HostLoginParameter = "hostLogin";

    public override string Name => "HostLogin";

    public override Task ResolveAsync(ITenantResolveContext context)
    {
        var services = ((IServiceProviderAccessor)context).ServiceProvider;
        var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;
        if (httpContext is null || !IsHostLogin(httpContext.Request))
        {
            return Task.CompletedTask;
        }

        context.Handled = true;
        context.TenantIdOrName = null;

        var tenantKey = services.GetRequiredService<IOptions<AbpAspNetCoreMultiTenancyOptions>>().Value.TenantKey;
        if (httpContext.Request.Path.Equals(AuthorizePath, StringComparison.OrdinalIgnoreCase)
            && httpContext.Request.Cookies.ContainsKey(tenantKey))
        {
            AbpMultiTenancyCookieHelper.SetTenantCookie(httpContext, null, tenantKey);
        }

        return Task.CompletedTask;
    }

    internal static bool IsHostLogin(HttpRequest request)
    {
        if (request.Path.Equals(AuthorizePath, StringComparison.OrdinalIgnoreCase))
        {
            return IsHostLoginQuery(request.Query["__tenant"], request.Query[HostLoginParameter]);
        }

        if (!IsAccountLoginPath(request.Path)
            || request.Query["ReturnUrl"] is not { Count: 1 } returnUrls
            || returnUrls[0] is not { } returnUrl)
        {
            return false;
        }

        var separator = returnUrl.IndexOf('?');
        if (separator < 0 || !returnUrl.AsSpan(0, separator).Equals(
                string.Concat(request.PathBase.Value, AuthorizePath), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parameters = QueryHelpers.ParseQuery(returnUrl[separator..]);
        return IsHostLoginQuery(parameters.GetValueOrDefault("__tenant"), parameters.GetValueOrDefault(HostLoginParameter));
    }

    private static bool IsHostLoginQuery(StringValues tenants, StringValues markers)
    {
        foreach (var tenant in tenants)
        {
            if (!string.IsNullOrWhiteSpace(tenant))
            {
                return false;
            }
        }

        return markers.Count == 1 && string.Equals(markers[0]?.Trim(), "1", StringComparison.Ordinal);
    }

    private static bool IsAccountLoginPath(PathString path)
    {
        return path.Equals("/Account/Login", StringComparison.OrdinalIgnoreCase)
               || path.Equals("/Account/TwoFactorVerification", StringComparison.OrdinalIgnoreCase)
               || path.Equals("/Account/Register", StringComparison.OrdinalIgnoreCase)
               || path.Equals("/Account/ForgotPassword", StringComparison.OrdinalIgnoreCase)
               || path.Equals("/Account/ResetPassword", StringComparison.OrdinalIgnoreCase);
    }
}
