using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

[Authorize]
public class IdentityClaimAppService : AbpAdminAppService, IIdentityClaimAppService
{
    private readonly IdentityUserManager _userManager;
    private readonly IdentityRoleManager _roleManager;

    public IdentityClaimAppService(IdentityUserManager userManager, IdentityRoleManager roleManager)
    {
        _userManager = userManager;
        _roleManager = roleManager;
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task<List<ClaimValueDto>> GetUserClaimsAsync(Guid userId)
    {
        await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(userId, IdentityPermissions.Users.Update);
        var user = await _userManager.GetByIdAsync(userId);
        var claims = await _userManager.GetClaimsAsync(user);
        return claims.Select(x => new ClaimValueDto { ClaimType = x.Type, ClaimValue = x.Value }).ToList();
    }

    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task UpdateUserClaimsAsync(Guid userId, List<ClaimValueDto> claims)
    {
        await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(userId, IdentityPermissions.Users.Update);
        IdentityClaimAuthorityGuard.EnsureNoAuthoritativeClaimTypes(
            claims.Select(x => (ClaimType: (string?)x.ClaimType, ClaimValue: (string?)x.ClaimValue)));

        var user = await _userManager.GetByIdAsync(userId);
        var current = await _userManager.GetClaimsAsync(user);
        await _userManager.RemoveClaimsAsync(user, current);
        await _userManager.AddClaimsAsync(
            user,
            claims.Where(x => !string.IsNullOrWhiteSpace(x.ClaimType))
                .Select(x => new Claim(x.ClaimType, x.ClaimValue ?? string.Empty)));
    }

    [Authorize(IdentityPermissions.Roles.Update)]
    public virtual async Task<List<ClaimValueDto>> GetRoleClaimsAsync(Guid roleId)
    {
        var role = await _roleManager.GetByIdAsync(roleId);
        var claims = await _roleManager.GetClaimsAsync(role);
        return claims.Select(x => new ClaimValueDto { ClaimType = x.Type, ClaimValue = x.Value }).ToList();
    }

    [Authorize(IdentityPermissions.Roles.Update)]
    public virtual async Task UpdateRoleClaimsAsync(Guid roleId, List<ClaimValueDto> claims)
    {
        IdentityClaimAuthorityGuard.EnsureNoAuthoritativeClaimTypes(
            claims.Select(x => (ClaimType: (string?)x.ClaimType, ClaimValue: (string?)x.ClaimValue)));

        var role = await _roleManager.GetByIdAsync(roleId);
        var current = await _roleManager.GetClaimsAsync(role);

        var requested = claims
            .Where(x => !string.IsNullOrWhiteSpace(x.ClaimType))
            .GroupBy(x => (Type: x.ClaimType, Value: x.ClaimValue ?? string.Empty))
            .Select(g => new Claim(g.Key.Type, g.Key.Value))
            .ToList();

        var requestedPairs = requested.Select(c => (c.Type, c.Value)).ToHashSet();
        var toRemove = current.Where(c => !requestedPairs.Contains((c.Type, c.Value))).ToList();
        var existingPairs = current.Select(c => (c.Type, c.Value)).ToHashSet();
        var toAdd = requested.Where(c => !existingPairs.Contains((c.Type, c.Value))).ToList();

        foreach (var claim in toRemove)
        {
            await _roleManager.RemoveClaimAsync(role, claim);
        }

        foreach (var claim in toAdd)
        {
            await _roleManager.AddClaimAsync(role, claim);
        }
    }
}
