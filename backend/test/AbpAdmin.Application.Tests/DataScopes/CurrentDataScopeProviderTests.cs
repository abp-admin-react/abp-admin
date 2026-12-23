using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Xunit;

namespace AbpAdmin.DataScopes;

public abstract class CurrentDataScopeProviderTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ICurrentDataScopeProvider _provider;
    private readonly IRepository<RoleDataScope, Guid> _scopeRepository;
    private readonly IIdentityRoleRepository _roleRepository;
    private readonly OrganizationUnitManager _organizationManager;
    private readonly IdentityUserManager _userManager;
    private readonly ICurrentTenant _tenant;
    private readonly ICurrentPrincipalAccessor _principal;

    protected CurrentDataScopeProviderTests()
    {
        _provider = GetRequiredService<ICurrentDataScopeProvider>();
        _scopeRepository = GetRequiredService<IRepository<RoleDataScope, Guid>>();
        _roleRepository = GetRequiredService<IIdentityRoleRepository>();
        _organizationManager = GetRequiredService<OrganizationUnitManager>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _tenant = GetRequiredService<ICurrentTenant>();
        _principal = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private async Task<RoleDataScope> CreateScopeAsync(DataScopeTypeEnum type, Guid[]? organizationIds = null, string? roleName = null)
    {
        roleName ??= $"scope-{Guid.NewGuid():N}";
        var scope = new RoleDataScope(Guid.NewGuid(), roleName, type, _tenant.Id);
        foreach (var id in organizationIds ?? [])
        {
            scope.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(scope.Id, id));
        }
        await WithUnitOfWorkAsync(async () =>
        {
            await _roleRepository.InsertAsync(new IdentityRole(Guid.NewGuid(), roleName, _tenant.Id));
            await _scopeRepository.InsertAsync(scope);
        });
        return scope;
    }

    private async Task<IdentityUser> CreateUserAsync()
    {
        var name = $"scope-user-{Guid.NewGuid():N}";
        var user = new IdentityUser(Guid.NewGuid(), name, $"{name}@test.com", _tenant.Id);
        await WithUnitOfWorkAsync(async () =>
            (await _userManager.CreateAsync(user, "Test@123456")).Succeeded.ShouldBeTrue());
        return user;
    }

    private async Task<OrganizationUnit> CreateOrganizationAsync(Guid? parentId = null)
    {
        var unit = new OrganizationUnit(Guid.NewGuid(), $"Scope-{Guid.NewGuid():N}", parentId, _tenant.Id);
        await WithUnitOfWorkAsync(() => _organizationManager.CreateAsync(unit));
        return unit;
    }

    private IDisposable AsUser(Guid userId, params string[] roleNames)
    {
        var claims = new List<Claim> { new(AbpClaimTypes.UserId, userId.ToString()) };
        claims.AddRange(roleNames.Select(role => new Claim(AbpClaimTypes.Role, role)));
        if (_tenant.Id.HasValue)
        {
            claims.Add(new Claim(AbpClaimTypes.TenantId, _tenant.Id.Value.ToString()));
        }
        return _principal.Change(new ClaimsPrincipal(new ClaimsIdentity(claims, "Testing")));
    }

    private async Task<DataScopeSnapshot> ResolveAsync(Guid userId, params string[] roleNames)
    {
        using var principal = AsUser(userId, roleNames);
        return await WithUnitOfWorkAsync(() => _provider.GetAsync());
    }

    private Task<DataScopeSnapshot> EmployeesAsync() => WithUnitOfWorkAsync(() => _provider.GetEmployeeAsync());

    private async Task AddRoleAsync(Guid userId, string name)
    {
        var user = await _userManager.GetByIdAsync(userId);
        (await _userManager.AddToRoleAsync(user, name)).Succeeded.ShouldBeTrue();
    }

    private async Task<PermissionGrant> GrantDirectoryAsync(string roleName)
    {
        var grant = new PermissionGrant(Guid.NewGuid(), IdentityPermissions.Users.Default, "R", roleName, _tenant.Id);
        await WithUnitOfWorkAsync(() => GetRequiredService<IPermissionGrantRepository>().InsertAsync(grant));
        return grant;
    }

    [Fact]
    public async Task Employee_access_needs_a_current_role_with_its_own_query_grant_even_in_an_old_session()
    {
        var user = await CreateUserAsync();
        var business = await CreateScopeAsync(DataScopeTypeEnum.All);
        var role = business.RoleName;
        var grants = GetRequiredService<IPermissionGrantRepository>();
        await WithUnitOfWorkAsync(async () =>
        {
            await AddRoleAsync(user.Id, role);
            await grants.InsertAsync(new PermissionGrant(Guid.NewGuid(), IdentityPermissions.Users.Default, "U", user.Id.ToString()));
        });
        using var principal = AsUser(user.Id, role);
        (await WithUnitOfWorkAsync(() => _provider.GetAsync())).IsAll.ShouldBeTrue();
        (await EmployeesAsync()).SelfOnly.ShouldBeTrue();
        await WithUnitOfWorkAsync(() => _scopeRepository.InsertAsync(new RoleDataScope(Guid.NewGuid(), role,
            DataScopeTypeEnum.All, purpose: DataScopePurposeEnum.Employees)));
        (await EmployeesAsync()).IsAll.ShouldBeFalse();
        var grant = await GrantDirectoryAsync(role);
        (await EmployeesAsync()).IsAll.ShouldBeTrue();
        await WithUnitOfWorkAsync(() => grants.DeleteAsync(grant.Id));
        var revoked = await EmployeesAsync();
        revoked.UserId.ShouldBe(user.Id);
        revoked.IsAll.ShouldBeFalse();
        revoked.SelfOnly.ShouldBeTrue();
        await GrantDirectoryAsync(role);
        (await EmployeesAsync()).IsAll.ShouldBeTrue();
        await WithUnitOfWorkAsync(async () =>
            (await _userManager.RemoveFromRoleAsync(await _userManager.GetByIdAsync(user.Id), role)).Succeeded.ShouldBeTrue());
        (await EmployeesAsync()).IsAll.ShouldBeFalse();
    }

    [Fact]
    public async Task Employee_scopes_merge_direct_and_department_roles_and_follow_transfers()
    {
        var user = await CreateUserAsync();
        var root = await CreateOrganizationAsync();
        var child = await CreateOrganizationAsync(root.Id);
        var second = await CreateOrganizationAsync();
        var custom = await CreateOrganizationAsync();
        var direct = await CreateScopeAsync(DataScopeTypeEnum.All);
        var inherited = await CreateScopeAsync(DataScopeTypeEnum.SelfOnly);
        await WithUnitOfWorkAsync(async () =>
        {
            var role = await _roleRepository.FindByNormalizedNameAsync(inherited.RoleName.ToUpperInvariant());
            role.ShouldNotBeNull();
            await _organizationManager.AddRoleToOrganizationUnitAsync(role.Id, root.Id);
            await AddRoleAsync(user.Id, direct.RoleName);
            await _userManager.SetOrganizationUnitsAsync(user.Id, [root.Id, second.Id]);
            var scope = new RoleDataScope(Guid.NewGuid(), direct.RoleName, DataScopeTypeEnum.Custom,
                purpose: DataScopePurposeEnum.Employees);
            scope.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(scope.Id, custom.Id));
            scope.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(scope.Id, child.Id));
            await _scopeRepository.InsertAsync(scope);
            await _scopeRepository.InsertAsync(new RoleDataScope(Guid.NewGuid(), inherited.RoleName,
                DataScopeTypeEnum.CurrentOuAndChildren, purpose: DataScopePurposeEnum.Employees));
        });
        await GrantDirectoryAsync(direct.RoleName);
        await GrantDirectoryAsync(inherited.RoleName);
        using var principal = AsUser(user.Id, direct.RoleName, inherited.RoleName);
        var grants = GetRequiredService<IPermissionGrantRepository>();
        async Task GrantAsync(string role, string permission) =>
            await WithUnitOfWorkAsync(() => grants.InsertAsync(new PermissionGrant(Guid.NewGuid(), permission, "R", role)));
        await GrantAsync(direct.RoleName, EmployeeDirectoryPermissions.ViewContact);
        await GrantAsync(inherited.RoleName, EmployeeDirectoryPermissions.ViewContact);
        await GrantAsync(inherited.RoleName, EmployeeDirectoryPermissions.ViewSecurity);
        var combined = await WithUnitOfWorkAsync(() => _provider.GetEmployeeScopesAsync());
        var before = combined[EmployeeDirectoryPermissions.Query];
        combined[EmployeeDirectoryPermissions.ViewContact].OrganizationUnitIds.Order().ShouldBe(before.OrganizationUnitIds.Order());
        combined[EmployeeDirectoryPermissions.ViewSecurity].OrganizationUnitIds.Order()
            .ShouldBe(new[] { root.Id, child.Id, second.Id }.Order());
        before.IsAll.ShouldBeFalse();
        before.SelfOnly.ShouldBeFalse();
        before.OrganizationUnitIds.Order().ShouldBe(new[] { root.Id, child.Id, second.Id, custom.Id }.Order());
        await WithUnitOfWorkAsync(() => _userManager.SetOrganizationUnitsAsync(user.Id, [second.Id]));
        var moved = await WithUnitOfWorkAsync(() => _provider.GetEmployeeScopesAsync());
        moved[EmployeeDirectoryPermissions.Query].OrganizationUnitIds.Order().ShouldBe(new[] { child.Id, custom.Id }.Order());
        moved[EmployeeDirectoryPermissions.ViewContact].OrganizationUnitIds.Order().ShouldBe(new[] { child.Id, custom.Id }.Order());
        moved[EmployeeDirectoryPermissions.ViewSecurity].OrganizationUnitIds.ShouldBeEmpty();
        moved[EmployeeDirectoryPermissions.ViewSecurity].SelfOnly.ShouldBeFalse();
    }

    [Fact]
    public async Task Explicit_employee_department_scope_without_memberships_is_empty_and_ignores_foreign_grants()
    {
        var role = $"staff-{Guid.NewGuid():N}";
        using (_tenant.Change(Guid.NewGuid()))
        {
            await GrantDirectoryAsync(role);
        }
        using (_tenant.Change(Guid.NewGuid()))
        {
            var user = await CreateUserAsync();
            await CreateScopeAsync(DataScopeTypeEnum.All, roleName: role);
            await WithUnitOfWorkAsync(async () =>
            {
                await AddRoleAsync(user.Id, role);
                await _scopeRepository.InsertAsync(new RoleDataScope(Guid.NewGuid(), role, DataScopeTypeEnum.CurrentOu,
                    _tenant.Id, DataScopePurposeEnum.Employees));
            });
            using var principal = AsUser(user.Id, role);
            var foreignOnly = await EmployeesAsync();
            foreignOnly.SelfOnly.ShouldBeFalse();
            foreignOnly.IsAll.ShouldBeFalse();
            foreignOnly.OrganizationUnitIds.ShouldBeEmpty();
            await GrantDirectoryAsync(role);
            var current = await EmployeesAsync();
            current.SelfOnly.ShouldBeFalse();
            current.IsAll.ShouldBeFalse();
            current.OrganizationUnitIds.ShouldBeEmpty();
            using (_tenant.Change(null))
                (await EmployeesAsync()).UserId.ShouldBeNull();
        }
    }

    [Fact]
    public async Task Employee_grantor_can_only_manage_selected_departments_and_cannot_expand_business_privileges()
    {
        var user = await CreateUserAsync();
        var grantor = await CreateScopeAsync(DataScopeTypeEnum.SelfOnly);
        var inside = await CreateOrganizationAsync();
        var second = await CreateOrganizationAsync();
        var outside = await CreateOrganizationAsync();
        var target = $"target-{Guid.NewGuid():N}";
        await WithUnitOfWorkAsync(async () =>
        {
            await AddRoleAsync(user.Id, grantor.RoleName);
            await _roleRepository.InsertAsync(new IdentityRole(Guid.NewGuid(), target));
            var scope = new RoleDataScope(Guid.NewGuid(), grantor.RoleName, DataScopeTypeEnum.Custom,
                purpose: DataScopePurposeEnum.Employees);
            foreach (var id in new[] { inside.Id, second.Id })
                scope.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(scope.Id, id));
            await _scopeRepository.InsertAsync(scope);
        });
        await GrantDirectoryAsync(grantor.RoleName);
        using var principal = AsUser(user.Id, grantor.RoleName);
        var service = GetRequiredService<IRoleDataScopeAppService>();
        var input = new CreateUpdateRoleDataScopeDto
        {
            RoleName = target, ScopeType = DataScopeTypeEnum.Custom, CustomOrganizationUnitIds = [inside.Id]
        };
        var denied = await Should.ThrowAsync<BusinessException>(() => service.CreateAsync(input));
        denied.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeCustomOuOutOfScope);

        input.Purpose = DataScopePurposeEnum.Employees;
        var created = await service.CreateAsync(input);
        input.CustomOrganizationUnitIds = [inside.Id, outside.Id];
        denied = await Should.ThrowAsync<BusinessException>(() => service.UpdateAsync(created.Id, input));
        denied.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeCustomOuOutOfScope);
        input.CustomOrganizationUnitIds = [inside.Id, second.Id, second.Id];
        await service.UpdateAsync(created.Id, input);
        (await service.GetAsync(created.Id)).CustomOrganizationUnitIds.Order().ShouldBe(new[] { inside.Id, second.Id }.Order());
        await service.DeleteAsync(created.Id);
    }

    [Fact]
    public async Task Admin_scope_requires_current_membership_not_a_stale_claim()
    {
        var user = await CreateUserAsync();
        using var principal = AsUser(user.Id, "admin");
        (await EmployeesAsync()).IsAll.ShouldBeFalse();
        await WithUnitOfWorkAsync(() => AddRoleAsync(user.Id, "admin"));
        (await EmployeesAsync()).IsAll.ShouldBeTrue();
        await WithUnitOfWorkAsync(async () =>
            (await _userManager.RemoveFromRoleAsync(await _userManager.GetByIdAsync(user.Id), "admin")).Succeeded.ShouldBeTrue());
        (await EmployeesAsync()).IsAll.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_Roles_Or_Unconfigured_Roles_Are_Fail_Closed(bool hasUnconfiguredRole)
    {
        var user = await CreateUserAsync();
        var snapshot = await ResolveAsync(user.Id, hasUnconfiguredRole ? ["unconfigured"] : []);
        snapshot.IsAll.ShouldBeFalse();
        snapshot.SelfOnly.ShouldBeFalse();
        snapshot.OrganizationUnitIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task Same_session_reads_committed_restrictions_even_if_no_invalidation_is_delivered()
    {
        var user = await CreateUserAsync();
        var role = await CreateScopeAsync(DataScopeTypeEnum.All);
        (await ResolveAsync(user.Id, role.RoleName)).IsAll.ShouldBeTrue();

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await _scopeRepository.GetAsync(role.Id);
            stored.SetScopeType(DataScopeTypeEnum.SelfOnly);
            await _scopeRepository.UpdateAsync(stored);
        });
        var updated = await ResolveAsync(user.Id, role.RoleName);
        updated.IsAll.ShouldBeFalse();
        updated.SelfOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task Old_request_cannot_repopulate_the_new_sessions_scope_after_role_removal()
    {
        var user = await CreateUserAsync();
        var self = await CreateScopeAsync(DataScopeTypeEnum.SelfOnly);
        (await ResolveAsync(user.Id, "admin", self.RoleName)).IsAll.ShouldBeTrue();
        var current = await ResolveAsync(user.Id, self.RoleName);
        current.IsAll.ShouldBeFalse();
        current.SelfOnly.ShouldBeTrue();
        (await ResolveAsync(user.Id)).SelfOnly.ShouldBeFalse();
    }

    [Fact]
    public async Task Admin_Does_Not_Need_A_Separate_Data_Scope_Configuration()
    {
        var user = await CreateUserAsync();
        (await ResolveAsync(user.Id, "admin")).IsAll.ShouldBeTrue();
    }

    [Fact]
    public async Task All_Role_Overrides_Restricted_Roles()
    {
        var user = await CreateUserAsync();
        var all = await CreateScopeAsync(DataScopeTypeEnum.All);
        var self = await CreateScopeAsync(DataScopeTypeEnum.SelfOnly);
        (await ResolveAsync(user.Id, self.RoleName, all.RoleName)).IsAll.ShouldBeTrue();
    }

    [Fact]
    public async Task Custom_Organization_And_Self_Roles_Are_Combined_Without_Duplicates()
    {
        var user = await CreateUserAsync();
        var first = await CreateOrganizationAsync();
        var second = await CreateOrganizationAsync();
        var customFirst = await CreateScopeAsync(DataScopeTypeEnum.Custom, [first.Id]);
        var customBoth = await CreateScopeAsync(DataScopeTypeEnum.Custom, [first.Id, second.Id]);
        var self = await CreateScopeAsync(DataScopeTypeEnum.SelfOnly);
        var snapshot = await ResolveAsync(user.Id, customFirst.RoleName, self.RoleName, customBoth.RoleName);
        snapshot.IsAll.ShouldBeFalse();
        snapshot.SelfOnly.ShouldBeTrue();
        snapshot.UserId.ShouldBe(user.Id);
        snapshot.OrganizationUnitIds.OrderBy(id => id).ShouldBe(new[] { first.Id, second.Id }.OrderBy(id => id));
    }

    [Theory]
    [InlineData(DataScopeTypeEnum.CurrentOu)]
    [InlineData(DataScopeTypeEnum.CurrentOuAndChildren)]
    public async Task Current_Organization_Uses_All_User_Memberships_And_Only_Their_Subtrees(DataScopeTypeEnum type)
    {
        var user = await CreateUserAsync();
        var first = await CreateOrganizationAsync();
        var child = await CreateOrganizationAsync(first.Id);
        var second = await CreateOrganizationAsync();
        var other = await CreateOrganizationAsync();
        var memberships = new[] { first.Id, second.Id };
        await WithUnitOfWorkAsync(() => _userManager.SetOrganizationUnitsAsync(user.Id, memberships));
        await WithUnitOfWorkAsync(async () =>
        {
            var storedUser = await _userManager.GetByIdAsync(user.Id);
            var storedUnits = await _userManager.GetOrganizationUnitsAsync(storedUser);
            storedUnits.Select(unit => unit.Id).OrderBy(id => id).ShouldBe(memberships.OrderBy(id => id));
        });
        var role = await CreateScopeAsync(type);
        var snapshot = await ResolveAsync(user.Id, role.RoleName);
        var expected = type == DataScopeTypeEnum.CurrentOuAndChildren
            ? new[] { first.Id, child.Id, second.Id }
            : new[] { first.Id, second.Id };
        snapshot.OrganizationUnitIds.OrderBy(id => id).ShouldBe(expected.OrderBy(id => id));
        snapshot.OrganizationUnitIds.ShouldNotContain(other.Id);
        snapshot.IsAll.ShouldBeFalse();
    }

    [Fact]
    public async Task Same_Role_Name_Does_Not_Read_Another_Tenants_Data_Scope()
    {
        var roleName = $"shared-{Guid.NewGuid():N}";
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        using (_tenant.Change(tenantA))
        {
            await CreateScopeAsync(DataScopeTypeEnum.All, roleName: roleName);
        }
        using (_tenant.Change(tenantB))
        {
            var user = await CreateUserAsync();
            await CreateScopeAsync(DataScopeTypeEnum.SelfOnly, roleName: roleName);
            var snapshot = await ResolveAsync(user.Id, roleName);
            snapshot.IsAll.ShouldBeFalse();
            snapshot.SelfOnly.ShouldBeTrue();
            snapshot.OrganizationUnitIds.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Changed_Role_Scope_Applies_To_The_Next_Request()
    {
        var user = await CreateUserAsync();
        var role = await CreateScopeAsync(DataScopeTypeEnum.SelfOnly);
        (await ResolveAsync(user.Id, role.RoleName)).IsAll.ShouldBeFalse();
        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await _scopeRepository.GetAsync(role.Id);
            stored.SetScopeType(DataScopeTypeEnum.All);
            await _scopeRepository.UpdateAsync(stored);
        });
        (await ResolveAsync(user.Id, role.RoleName)).IsAll.ShouldBeTrue();
    }
}
