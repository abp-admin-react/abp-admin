using System;
using System.Collections.Generic;
using System.Security.Claims;
using Volo.Abp;
using Volo.Abp.Security.Claims;

namespace AbpAdmin.Identity;

public static class IdentityClaimAuthorityGuard
{
    private static readonly string[] AliasClaimTypes = {
        "role", "roles", ClaimTypes.Role, EmployeeRegistry.VersionClaim, EmployeeRegistry.SourceClaim, EmployeeRegistry.SwitchedAccountClaim, AbpClaimTypes.SessionId,
        AbpClaimTypes.UserId, ClaimTypes.NameIdentifier, "sub", AbpClaimTypes.TenantId,
        AbpClaimTypes.ImpersonatorUserId, AbpClaimTypes.ImpersonatorTenantId
    };

    public static bool ContainsAuthoritativeClaimType(IEnumerable<(string? ClaimType, string? ClaimValue)> claims)
    {
        var runtimeRole = AbpClaimTypes.Role;
        foreach (var (type, _) in claims)
        {
            if (string.IsNullOrWhiteSpace(type))
            {
                continue;
            }

            if (type.Equals(runtimeRole, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (var alias in AliasClaimTypes)
            {
                if (type.Equals(alias, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static void EnsureNoAuthoritativeClaimTypes(IEnumerable<(string? ClaimType, string? ClaimValue)> claims)
    {
        if (ContainsAuthoritativeClaimType(claims))
        {
            throw new BusinessException(AbpAdminIdentityClaimsErrorCodes.CannotCarryRole);
        }
    }
}
