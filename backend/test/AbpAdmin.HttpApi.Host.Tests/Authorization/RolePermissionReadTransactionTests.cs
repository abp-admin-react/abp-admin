using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Controllers;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Identity;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using DictionaryPermissions = EasyAbp.Abp.DataDictionary.Permissions.DataDictionaryPermissions.DataDictionary;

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
        var admin = (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("superadmin")).ShouldNotBeNull();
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
        result.IsDefault.ShouldBe(role.IsDefault);
        result.Groups.SelectMany(group => group.Permissions)
            .ShouldContain(permission => permission.Name == IdentityPermissions.Roles.ManagePermissions && permission.IsGranted);
        result.Groups.SelectMany(group => group.Permissions).ShouldAllBe(permission => !permission.IsEditable);
        var roleMenu = Flatten(result.MenuTree).Single(item => item.TemplateKey == "identity-roles");
        roleMenu.PermissionNames.ShouldContain(IdentityPermissions.Roles.Default);
        roleMenu.Visibility.RequiredPermissionName.ShouldBe(IdentityPermissions.Roles.Default);
        roleMenu.IsCustomTitle.ShouldBeFalse();
        var catalog = result.PermissionUsages.ToDictionary(usage => usage.Name);
        var pages = Flatten(result.MenuTree).ToList();
        var owners = pages.SelectMany(page => page.PrimaryPermissionNames.Select(name => (name, page.Id)))
            .ToDictionary(pair => pair.name, pair => pair.Id);
        owners.Keys.Order().ShouldBe(pages.SelectMany(page => page.PermissionNames).Distinct().Order());
        owners[IdentityPermissions.Roles.Default].ShouldBe(roleMenu.Id);
        owners["Finance.Voucher.Reverse"].ShouldBe(pages.Single(page => page.TemplateKey == "finance-vouchers").Id);
        foreach (var page in pages)
            page.PrimaryPermissionNames.ShouldBe(page.PermissionNames.Where(name => owners[name] == page.Id));

        static IEnumerable<Menus.MenuTreeDto> Nodes(IEnumerable<Menus.MenuTreeDto> items) =>
            items.SelectMany(item => Nodes(item.Children).Prepend(item));
        var tree = await services.GetRequiredService<Menus.IMenuAppService>().GetTreeAsync();
        var editableMenus = Nodes(tree.Items).ToDictionary(m => m.Id);
        var available = result.Groups.SelectMany(g => g.Permissions).Select(p => p.Name).ToHashSet();
        foreach (var page in pages.Where(p => editableMenus.ContainsKey(p.Id)))
            editableMenus[page.Id].PagePermissionNames.Where(available.Contains)
                .ShouldBe(page.PermissionNames, page.Title);
        pages.Single(item => item.TemplateKey == "identity-users").PermissionNames
            .ShouldContain(AbpAdminPermissions.Identity.Users.Export);
        pages.Single(item => item.TemplateKey == "finance-vouchers").PermissionNames.ShouldContain("Finance.Adjust.ApproveOwn");
        catalog["Finance.Adjust.ApproveOwn"].IndividualOnly.ShouldBeTrue();
        catalog["TokenGateway.Plans.Manage"].Section.ShouldNotBeNullOrWhiteSpace();

        pages.ShouldNotContain(page => page.TemplateKey == "data-dictionary");
        foreach (var name in new[] { DictionaryPermissions.Default, DictionaryPermissions.Create,
                     DictionaryPermissions.Update, DictionaryPermissions.Delete, DictionaryPermissions.Manage })
        {
            available.ShouldContain(name);
            catalog[name].Section.ShouldBe(catalog[DictionaryPermissions.Default].Section);
            catalog[name].Description.ShouldNotBeNullOrWhiteSpace();
            catalog[name].Description.ShouldNotStartWith("RoleUsage:");
        }

        var covered = pages.SelectMany(page => page.PermissionNames).Concat(catalog.Keys).ToHashSet();
        result.Groups.SelectMany(group => group.Permissions).Select(p => p.Name)
            .Where(name => !covered.Contains(name)).ShouldBeEmpty();
        db.Database.CurrentTransaction.ShouldBeNull();
        await request.CompleteAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Button_configuration_only_changes_the_layout_and_preserves_entry_conditions_and_grants()
    {
        var app = await HostTestBed.HostTask;
        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Single(item => item.RoutePattern.RawText?.TrimStart('/') == "api/app/menu/{id}/buttons");
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.ShouldBe(["PUT"]);
        endpoint.Metadata.GetMetadata<IAllowAnonymous>().ShouldBeNull();
        var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(item => item.Policy).ToList();
        policies.ShouldContain(AbpAdminPermissions.Menus.Default);
        policies.ShouldContain(AbpAdminPermissions.Menus.Update);

        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var admin = (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("superadmin")).ShouldNotBeNull();
        var role = (await services.GetRequiredService<IdentityRoleManager>().FindByNameAsync("admin")).ShouldNotBeNull();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, admin.Id.ToString()),
            new Claim(AbpClaimTypes.UserName, admin.UserName),
            new Claim(AbpClaimTypes.Role, role.Name)
        ], "Testing"));
        using var signedIn = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(principal);
        var roles = services.GetRequiredService<IRolePermissionAppService>();
        var menus = services.GetRequiredService<Menus.IMenuAppService>();
        var before = await roles.GetAsync(role.Id, role.Name);
        var users = Flatten(before.MenuTree).Single(page => page.TemplateKey == "identity-users");
        var original = await menus.GetAsync(users.Id);
        string[] selection = [IdentityPermissions.Users.Update, IdentityPermissions.Users.Create];
        await menus.UpdateButtonsAsync(users.Id, new Menus.MenuButtonsUpdateDto
        {
            PermissionNames = selection, ConcurrencyStamp = original.ConcurrencyStamp!
        });
        var after = await roles.GetAsync(role.Id, role.Name);
        var updated = Flatten(after.MenuTree).Single(page => page.Id == users.Id);
        updated.PermissionNames.ShouldBe(selection);
        updated.PrimaryPermissionNames.ShouldBe(selection);
        updated.Visibility.RequiredPermissionName.ShouldBe(IdentityPermissions.Users.Default);
        updated.Visibility.AnyPermissionNames.ShouldBe(users.Visibility.AnyPermissionNames);
        after.Groups.SelectMany(group => group.Permissions).Select(p => (p.Name, p.IsGranted, p.IsEditable))
            .ShouldBe(before.Groups.SelectMany(group => group.Permissions).Select(p => (p.Name, p.IsGranted, p.IsEditable)));
        await work.RollbackAsync();
    }

    [RequiresHostDatabaseFact]
    public async Task Role_Permission_Operator_Can_Read_Navigation_Without_Menu_Administration()
    {
        var app = await HostTestBed.HostTask;
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var role = new IdentityRole(Guid.NewGuid(), "qa-navigation-" + Guid.NewGuid().ToString("N"));
        (await services.GetRequiredService<IdentityRoleManager>().CreateAsync(role)).Succeeded.ShouldBeTrue();
        var userId = Guid.NewGuid();
        await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync(UserPermissionValueProvider.ProviderName,
            userId.ToString(), [IdentityPermissions.Roles.ManagePermissions]);
        await work.SaveChangesAsync();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, userId.ToString())], "Testing"));
        using var signedIn = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(principal);
        var checker = services.GetRequiredService<IPermissionChecker>();
        (await checker.IsGrantedAsync(AbpAdminPermissions.Menus.Default)).ShouldBeFalse();
        (await checker.IsGrantedAsync(IdentityPermissions.Roles.Default)).ShouldBeFalse();
        var result = await services.GetRequiredService<IRolePermissionAppService>().GetAsync(role.Id, role.Name);
        var returned = result.Groups.SelectMany(group => group.Permissions).ToDictionary(p => p.Name);
        returned[IdentityPermissions.Roles.ManagePermissions].IsEditable.ShouldBeTrue();
        returned[IdentityPermissions.Roles.Default].IsEditable.ShouldBeFalse();
        var items = Flatten(result.MenuTree).ToList();
        var roleMenu = items.Single(item => item.TemplateKey == "identity-roles");
        roleMenu.PermissionNames.ShouldContain(IdentityPermissions.Roles.Default);
        roleMenu.PermissionNames.ShouldContain(IdentityPermissions.Roles.ManagePermissions);
        items.SelectMany(item => item.PermissionNames).All(returned.ContainsKey).ShouldBeTrue();
        result.PermissionUsages.All(usage => returned.ContainsKey(usage.Name)).ShouldBeTrue();
        await work.RollbackAsync();
    }
}
