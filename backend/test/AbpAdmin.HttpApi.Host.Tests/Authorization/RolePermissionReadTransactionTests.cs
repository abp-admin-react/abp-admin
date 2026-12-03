using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Controllers;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Identity;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Authorization;

public class RolePermissionReadTransactionTests
{
    private static IEnumerable<RolePermissionMenuItemDto> Flatten(IEnumerable<RolePermissionMenuItemDto> items) =>
        items.SelectMany(item => Flatten(item.Children).Prepend(item));

    [RequiresHostDatabaseFact]
    public async Task Controller_Reads_Grants_When_Authenticated_Get_Already_Has_A_Nontransactional_Unit()
    {
        var app = await HostTestBed.HostTask;
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var request = services.GetRequiredService<IUnitOfWorkManager>().Begin(
            requiresNew: true, isTransactional: false);
        var admin = (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("admin")).ShouldNotBeNull();
        var role = (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldNotBeNull();
        var db = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        db.Database.CurrentTransaction.ShouldBeNull();

        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, admin.Id.ToString()),
            new Claim(AbpClaimTypes.UserName, admin.UserName),
            new Claim(AbpClaimTypes.Role, role.Name),
        ], "Testing"));
        using var signedIn = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(principal);
        var controller = ActivatorUtilities.CreateInstance<RolePermissionController>(services);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = services, User = principal },
        };
        var result = await controller.GetAsync(role.Id, role.Name);
        result.Groups.SelectMany(group => group.Permissions)
            .ShouldContain(permission => permission.Name == IdentityPermissions.Roles.ManagePermissions);
        var roleMenu = Flatten(result.MenuTree).Single(item => item.TemplateKey == "identity-roles");
        roleMenu.PermissionNames.ShouldContain(IdentityPermissions.Roles.Default);
        roleMenu.IsCustomTitle.ShouldBeFalse();
        var catalog = result.PermissionUsages.ToDictionary(usage => usage.Name);
        var pages = Flatten(result.MenuTree).ToList();
        pages.Single(item => item.TemplateKey == "identity-users").PermissionNames
            .ShouldContain(AbpAdminPermissions.Identity.Users.Export);
        pages.Single(item => item.TemplateKey == "finance-vouchers").PermissionNames.ShouldContain("Finance.Adjust.ApproveOwn");
        catalog["Finance.Adjust.ApproveOwn"].IndividualOnly.ShouldBeTrue();
        catalog["TokenGateway.Plans.Manage"].Section.ShouldNotBeNullOrWhiteSpace();

        // Every permission shipped by the installed default modules has a page or a declared use.
        // External modules can still use their native ABP group on a customized installation.
        var covered = pages.SelectMany(page => page.PermissionNames).Concat(catalog.Keys).ToHashSet();
        result.Groups.SelectMany(group => group.Permissions).Select(p => p.Name)
            .Where(name => !covered.Contains(name)).ShouldBeEmpty();
        db.Database.CurrentTransaction.ShouldBeNull();
        await request.CompleteAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Role_Permission_Operator_Can_Read_Navigation_Without_Menu_Administration()
    {
        var app = await HostTestBed.HostTask;
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var role = (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldNotBeNull();
        var userId = Guid.NewGuid();
        await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync(UserPermissionValueProvider.ProviderName,
            userId.ToString(), [IdentityPermissions.Roles.ManagePermissions]);
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, userId.ToString())], "Testing"));
        using var signedIn = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(principal);
        var checker = services.GetRequiredService<IPermissionChecker>();
        (await checker.IsGrantedAsync(AbpAdminPermissions.Menus.Default)).ShouldBeFalse();
        (await checker.IsGrantedAsync(IdentityPermissions.Roles.Default)).ShouldBeFalse();
        var controller = ActivatorUtilities.CreateInstance<RolePermissionController>(services);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = services, User = principal }
        };

        var result = await controller.GetAsync(role.Id, role.Name);
        var returned = result.Groups.SelectMany(group => group.Permissions).ToDictionary(p => p.Name);
        returned[IdentityPermissions.Roles.ManagePermissions].IsEditable.ShouldBeTrue();
        returned[IdentityPermissions.Roles.Default].IsEditable.ShouldBeFalse();
        var items = Flatten(result.MenuTree).ToList();
        var roleMenu = items.Single(item => item.TemplateKey == "identity-roles");
        roleMenu.PermissionNames.ShouldContain(IdentityPermissions.Roles.Default);
        roleMenu.PermissionNames.ShouldContain(IdentityPermissions.Roles.ManagePermissions);
        items.SelectMany(item => item.PermissionNames).All(returned.ContainsKey).ShouldBeTrue();
        result.PermissionUsages.All(usage => returned.ContainsKey(usage.Name)).ShouldBeTrue();
    }
}
