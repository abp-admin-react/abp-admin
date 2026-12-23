using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;

namespace AbpAdmin.Identity;

internal static class EmployeeTicket
{
    private static readonly object ValidatedCookie = new();

    internal readonly record struct Reference(Guid? TenantId, EmployeeTicketKey Key)
    {
        public string Encode() => $"{TenantId:N}:{Key.UserId:N}:{Key.Version:N}:{Key.SessionId}";

        public static Reference? Parse(string? value)
        {
            if (value?.Split(':') is not [var tenant, var user, var version, var session] ||
                tenant.Length > 0 && !Guid.TryParseExact(tenant, "N", out _) ||
                !Guid.TryParseExact(user, "N", out var id) || !Guid.TryParseExact(version, "N", out var stamp) ||
                string.IsNullOrWhiteSpace(session)) return null;
            return new Reference(tenant.Length == 0 ? null : Guid.Parse(tenant), new(id, stamp, session));
        }

        public async Task<bool> IsActiveAsync(HttpContext context) =>
            (await context.RequestServices.GetRequiredService<EmployeeRegistry>()
                .FindActiveTicketsAsync(TenantId, [Key])).Contains(Key);
    }

    public static Reference? Read(ClaimsPrincipal principal)
    {
        if (!Guid.TryParse(principal.FindFirstValue(EmployeeRegistry.VersionClaim), out var version) ||
            ReadSubject(principal) is not { } subject) return null;
        return new(subject.Tenant, new(subject.Id, version, principal.FindFirstValue(AbpClaimTypes.SessionId)));
    }

    public static async Task<Reference?> GrantSourceAsync(HttpContext context)
    {
        if (Read(context.User) is not { Key.SessionId: { Length: > 0 } } source ||
            !await source.IsActiveAsync(context) || !await VerifyOriginAsync(context, context.User)) return null;
        return source;
    }

    public static async Task<bool> VerifyOriginAsync(HttpContext context, ClaimsPrincipal principal)
    {
        var encoded = principal.FindFirstValue(EmployeeRegistry.SourceClaim);
        if (encoded == null) return principal.FindFirst(EmployeeRegistry.SwitchedAccountClaim) == null &&
                                    principal.FindFirst(AbpClaimTypes.ImpersonatorUserId) == null;
        return Reference.Parse(encoded) is { } origin && await origin.IsActiveAsync(context);
    }

    private static (Guid Id, Guid? Tenant)? ReadSubject(ClaimsPrincipal principal)
    {
        var idText = principal.FindFirstValue(AbpClaimTypes.UserId)
                     ?? principal.FindFirstValue(ClaimTypes.NameIdentifier)
                     ?? principal.FindFirstValue("sub");
        var tenantText = principal.FindFirstValue(AbpClaimTypes.TenantId);
        if (!Guid.TryParse(idText, out var id) || tenantText != null && !Guid.TryParse(tenantText, out _))
            return null;
        return (id, tenantText == null ? null : Guid.Parse(tenantText));
    }

    public static async Task<Guid?> GetVersionAsync(HttpContext context, ClaimsPrincipal principal)
    {
        if (ReadSubject(principal) is not { } subject || !await VerifyOriginAsync(context, principal))
            return null;
        return await context.RequestServices.GetRequiredService<EmployeeRegistry>()
            .CurrentVersionAsync(subject.Id, subject.Tenant);
    }

    public static async Task StampCookieAsync(CookieSigningInContext cookie)
    {
        if (cookie.Principal?.Identity is not ClaimsIdentity identity ||
            await GetVersionAsync(cookie.HttpContext, cookie.Principal) is not { } version)
            throw new AbpAuthorizationException();

        foreach (var old in identity.FindAll(EmployeeRegistry.VersionClaim).ToArray())
            identity.RemoveClaim(old);
        identity.AddClaim(new Claim(EmployeeRegistry.VersionClaim, version.ToString("N")));
    }

    public static async Task ValidateCookieAsync(CookieValidatePrincipalContext cookie,
        Func<CookieValidatePrincipalContext, Task> validateSecurityStamp)
    {
        var principal = cookie.Principal;
        if (principal == null || !await IsCurrentAsync(cookie.HttpContext, principal))
        {
            cookie.RejectPrincipal();
            return;
        }
        await validateSecurityStamp(cookie);
        if (cookie.Principal?.Identity is not ClaimsIdentity identity) return;

        var version = principal.FindFirstValue(EmployeeRegistry.VersionClaim)!;
        if (!identity.HasClaim(c => c.Type == EmployeeRegistry.VersionClaim))
            identity.AddClaim(new Claim(EmployeeRegistry.VersionClaim, version));
        cookie.HttpContext.Items[ValidatedCookie] = cookie.Principal;
    }

    public static async Task<bool> IsCurrentAsync(HttpContext context, ClaimsPrincipal principal) =>
        ReferenceEquals(context.Items[ValidatedCookie], principal) ||
        Guid.TryParse(principal.FindFirstValue(EmployeeRegistry.VersionClaim), out var expected) &&
        await GetVersionAsync(context, principal) == expected;
}
