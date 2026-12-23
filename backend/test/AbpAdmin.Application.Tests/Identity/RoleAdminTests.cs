using AbpAdmin.Grids;
using System;
using System.Linq;
using System.Security.Claims;
using Volo.Abp.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.DataScopes;
using Microsoft.AspNetCore.Identity;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Identity;

public abstract class RoleAdminTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IIdentityRoleAppService _roleAppService;
    private readonly IRoleUserAdminAppService _roleUserAppService;
    private readonly IIdentityRoleRepository _roleRepository;
    private readonly IdentityUserManager _userManager;
    private readonly IRepository<RoleDataScope, Guid> _roleDataScopeRepository;

    protected RoleAdminTests()
    {
        _roleAppService = GetRequiredService<IIdentityRoleAppService>();
        _roleUserAppService = GetRequiredService<IRoleUserAdminAppService>();
        _roleRepository = GetRequiredService<IIdentityRoleRepository>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _roleDataScopeRepository = GetRequiredService<IRepository<RoleDataScope, Guid>>();
    }

    private async Task<Volo.Abp.Identity.IdentityRole> CreateRoleAsync(string roleName)
    {
        var role = new Volo.Abp.Identity.IdentityRole(Guid.NewGuid(), roleName);
        await WithUnitOfWorkAsync(() => _roleRepository.InsertAsync(role, autoSave: true));
        return role;
    }

    private async Task CreateUsersInRoleAsync(string roleName, string suffix, int count)
    {
        var users = Enumerable.Range(1, count)
            .Select(i => new Volo.Abp.Identity.IdentityUser(
                Guid.NewGuid(), $"ru-m{i}-{suffix}", $"m{i}-{suffix}@test.example"))
            .ToList();
        users.Add(new Volo.Abp.Identity.IdentityUser(
            Guid.NewGuid(), $"ru-out-{suffix}", $"out-{suffix}@test.example"));

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var user in users)
            {
                (await _userManager.CreateAsync(user)).CheckErrors();
            }

            foreach (var member in users.Take(count))
            {
                (await _userManager.AddToRoleAsync(member, roleName)).CheckErrors();
            }
        });
    }

    [Fact]
    public async Task Role_Remark_Should_Round_Trip_And_Survive_Updates_From_Older_Clients()
    {
        var roleName = $"remark-{Guid.NewGuid():N}";
        var create = new IdentityRoleCreateDto { Name = roleName };
        create.SetProperty(RoleRemarkConsts.PropertyName, "负责审核订单");

        var role = await _roleAppService.CreateAsync(create);
        role.GetProperty<string>(RoleRemarkConsts.PropertyName).ShouldBe("负责审核订单");

        var list = await _roleAppService.GetListAsync(new GetIdentityRolesInput { Filter = roleName });
        list.Items.Single(item => item.Id == role.Id)
            .GetProperty<string>(RoleRemarkConsts.PropertyName).ShouldBe("负责审核订单");

        var grid = await _roleUserAppService.QueryRolesAsync(new GridQueryInput
        {
            Keyword = "审核订单",
            Filters = [new() { Field = "name", Conditions = [new() { Op = "eq", Value = roleName }] }],
            Sort = [new() { Field = "extraProperties.Remark", Direction = "asc" }]
        });
        grid.TotalCount.ShouldBe(1);
        grid.Items.Single().Id.ShouldBe(role.Id);

        var detail = await _roleAppService.GetAsync(role.Id);
        detail.GetProperty<string>(RoleRemarkConsts.PropertyName).ShouldBe("负责审核订单");

        await _roleAppService.UpdateAsync(role.Id, new IdentityRoleUpdateDto
        {
            Name = detail.Name,
            IsDefault = detail.IsDefault,
            IsPublic = true,
            ConcurrencyStamp = detail.ConcurrencyStamp
        });

        detail = await _roleAppService.GetAsync(role.Id);
        detail.IsPublic.ShouldBeTrue();
        detail.GetProperty<string>(RoleRemarkConsts.PropertyName).ShouldBe("负责审核订单");

        var clear = new IdentityRoleUpdateDto
        {
            Name = detail.Name,
            IsDefault = detail.IsDefault,
            IsPublic = detail.IsPublic,
            ConcurrencyStamp = detail.ConcurrencyStamp
        };
        clear.SetProperty(RoleRemarkConsts.PropertyName, string.Empty);
        await _roleAppService.UpdateAsync(role.Id, clear);

        (await _roleAppService.GetAsync(role.Id)).GetProperty<string>(RoleRemarkConsts.PropertyName)
            .ShouldBe(string.Empty);
    }

    [Fact]
    public async Task UpdateAsync_Should_Change_Only_The_Selected_Static_Role_Remark_When_Names_Match()
    {
        var roleName = $"static-remark-{Guid.NewGuid():N}";
        var selectedRole = new Volo.Abp.Identity.IdentityRole(Guid.NewGuid(), roleName)
        {
            IsStatic = true,
            IsDefault = true,
            IsPublic = true
        };
        var otherRole = new Volo.Abp.Identity.IdentityRole(Guid.NewGuid(), roleName) { IsStatic = true };
        otherRole.SetProperty(RoleRemarkConsts.PropertyName, "另一角色的备注");
        await WithUnitOfWorkAsync(async () =>
        {
            await _roleRepository.InsertAsync(selectedRole, autoSave: true);
            await _roleRepository.InsertAsync(otherRole, autoSave: true);
        });

        var update = new IdentityRoleUpdateDto
        {
            Name = selectedRole.Name,
            IsDefault = selectedRole.IsDefault,
            IsPublic = selectedRole.IsPublic,
            ConcurrencyStamp = selectedRole.ConcurrencyStamp
        };
        update.SetProperty(RoleRemarkConsts.PropertyName, "只改这个角色的备注");
        await _roleAppService.UpdateAsync(selectedRole.Id, update);

        var selected = await _roleAppService.GetAsync(selectedRole.Id);
        selected.GetProperty<string>(RoleRemarkConsts.PropertyName).ShouldBe("只改这个角色的备注");
        selected.Name.ShouldBe(roleName);
        selected.IsStatic.ShouldBeTrue();
        selected.IsDefault.ShouldBeTrue();
        selected.IsPublic.ShouldBeTrue();
        (await _roleAppService.GetAsync(otherRole.Id)).GetProperty<string>(RoleRemarkConsts.PropertyName)
            .ShouldBe("另一角色的备注");
    }

    private async Task DeleteInTransactionAsync(Guid id)
    {
        using var work = GetRequiredService<UnitOfWorkManager>().Begin(
            new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
        await _roleAppService.DeleteAsync(id);
        await work.CompleteAsync();
    }

    [Fact]
    public async Task Admin_name_is_reserved_in_an_empty_tenant_and_a_legacy_default_can_only_be_cleared()
    {
        var tenantId = Guid.NewGuid();
        using var tenant = GetRequiredService<ICurrentTenant>().Change(tenantId);
        const string reservedName = "AdMiN";
        var createError = await Should.ThrowAsync<BusinessException>(() =>
            _roleAppService.CreateAsync(new IdentityRoleCreateDto { Name = reservedName }));
        createError.Code.ShouldBe(ClientErrorCodes.Forbidden);

        var ordinary = await _roleAppService.CreateAsync(new IdentityRoleCreateDto { Name = "reader" });
        var renameError = await Should.ThrowAsync<BusinessException>(() => _roleAppService.UpdateAsync(ordinary.Id,
            new IdentityRoleUpdateDto { Name = reservedName, ConcurrencyStamp = ordinary.ConcurrencyStamp }));
        renameError.Code.ShouldBe(ClientErrorCodes.Forbidden);
        (await _roleAppService.GetAsync(ordinary.Id)).Name.ShouldBe(ordinary.Name);

        var admin = new Volo.Abp.Identity.IdentityRole(Guid.NewGuid(), reservedName, tenantId) { IsDefault = true };
        await WithUnitOfWorkAsync(() => _roleRepository.InsertAsync(admin, autoSave: true));
        var cleared = await _roleAppService.UpdateAsync(admin.Id, new IdentityRoleUpdateDto
        {
            Name = admin.Name, IsDefault = false, ConcurrencyStamp = admin.ConcurrencyStamp
        });
        cleared.IsDefault.ShouldBeFalse();
        var setDefault = await Should.ThrowAsync<BusinessException>(() => _roleAppService.UpdateAsync(admin.Id,
            new IdentityRoleUpdateDto { Name = admin.Name, IsDefault = true, ConcurrencyStamp = cleared.ConcurrencyStamp }));
        setDefault.Code.ShouldBe(ClientErrorCodes.Forbidden);
        var renameAdmin = await Should.ThrowAsync<BusinessException>(() => _roleAppService.UpdateAsync(admin.Id,
            new IdentityRoleUpdateDto { Name = "renamed", ConcurrencyStamp = cleared.ConcurrencyStamp }));
        renameAdmin.Code.ShouldBe(ClientErrorCodes.Forbidden);
        (await Should.ThrowAsync<BusinessException>(() => DeleteInTransactionAsync(admin.Id)))
            .Code.ShouldBe(ClientErrorCodes.Forbidden);
        (await _roleAppService.GetAsync(admin.Id)).IsDefault.ShouldBeFalse();
    }

    [Fact]
    public async Task DeleteAsync_Should_Reject_When_Role_Has_Users()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var role = await CreateRoleAsync($"del-guard-{suffix}");
        await CreateUsersInRoleAsync(role.Name!, suffix, 3);

        var ex = await Should.ThrowAsync<BusinessException>(() => DeleteInTransactionAsync(role.Id));
        ex.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.RoleHasUsers);
        ex.Data["RoleName"]!.ToString().ShouldBe(role.Name);
        ex.Data["Count"]!.ToString().ShouldBe("3");

        (await WithUnitOfWorkAsync(() => _roleRepository.FindAsync(role.Id))).ShouldNotBeNull();
    }

    [Fact]
    public async Task DeleteAsync_preserves_department_bindings_until_explicitly_detached()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var role = await CreateRoleAsync($"dept-role-{suffix}");
        var departments = GetRequiredService<IOrganizationUnitAppService>();
        var unit = await departments.CreateAsync(new CreateOrganizationUnitDto { DisplayName = $"部门-{suffix}" });
        await WithUnitOfWorkAsync(() => GetRequiredService<OrganizationUnitManager>()
            .AddRoleToOrganizationUnitAsync(role.Id, unit.Id));
        var second = await departments.CreateAsync(new CreateOrganizationUnitDto { DisplayName = $"二部-{suffix}" });
        await WithUnitOfWorkAsync(() => GetRequiredService<OrganizationUnitManager>()
            .AddRoleToOrganizationUnitAsync(role.Id, second.Id));
        var denied = await Should.ThrowAsync<BusinessException>(() => DeleteInTransactionAsync(role.Id));
        denied.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.RoleHasDepartments);
        denied.Data["Count"].ShouldBe(2);
        await departments.RemoveRoleAsync(second.Id, role.Id);
        denied = await Should.ThrowAsync<BusinessException>(() => DeleteInTransactionAsync(role.Id));
        denied.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.RoleHasDepartments);
        denied.Data["Count"].ShouldBe(1);
        (await departments.GetRolesAsync(unit.Id)).Items.ShouldContain(item => item.Id == role.Id);
        await departments.RemoveRoleAsync(unit.Id, role.Id);
        await DeleteInTransactionAsync(role.Id);
        await DeleteInTransactionAsync(role.Id);
        (await WithUnitOfWorkAsync(() => _roleRepository.FindAsync(role.Id))).ShouldBeNull();
    }

    [Fact]
    public async Task DeleteAsync_Should_Succeed_And_Cascade_When_No_Users()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var role = await CreateRoleAsync($"del-ok-{suffix}");
        await WithUnitOfWorkAsync(() => _roleDataScopeRepository.InsertAsync(
            new RoleDataScope(Guid.NewGuid(), role.Name!, DataScopeTypeEnum.SelfOnly), autoSave: true));

        await DeleteInTransactionAsync(role.Id);

        await WithUnitOfWorkAsync(async () =>
        {
            (await _roleRepository.FindAsync(role.Id)).ShouldBeNull();
            (await _roleDataScopeRepository.FirstOrDefaultAsync(x => x.RoleName == role.Name!)).ShouldBeNull();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reusing_a_name_must_not_attach_abandoned_grants_or_scopes(bool grant)
    {
        var name = $"unused-{Guid.NewGuid():N}";
        if (grant)
            await WithUnitOfWorkAsync(() => GetRequiredService<IPermissionGrantRepository>().InsertAsync(
                new PermissionGrant(Guid.NewGuid(), IdentityPermissions.Users.Default, "R", name), autoSave: true));
        else
            await WithUnitOfWorkAsync(() => _roleDataScopeRepository.InsertAsync(
                new RoleDataScope(Guid.NewGuid(), name, DataScopeTypeEnum.SelfOnly), autoSave: true));
        await Should.ThrowAsync<UserFriendlyException>(() =>
            _roleAppService.CreateAsync(new IdentityRoleCreateDto { Name = name }));
        var original = await CreateRoleAsync($"old-{Guid.NewGuid():N}");
        await Should.ThrowAsync<UserFriendlyException>(() => _roleAppService.UpdateAsync(original.Id,
            new IdentityRoleUpdateDto { Name = name, ConcurrencyStamp = original.ConcurrencyStamp }));
        (await _roleRepository.GetAsync(original.Id)).Name.ShouldBe(original.Name);
        (await _roleRepository.FindByNormalizedNameAsync(name.ToUpperInvariant())).ShouldBeNull();
    }

    [Fact]
    public async Task Other_tenant_and_user_grants_do_not_reserve_a_host_role_name()
    {
        var name = Guid.NewGuid().ToString();
        var grants = GetRequiredService<IPermissionGrantRepository>();
        await WithUnitOfWorkAsync(async () =>
        {
            await grants.InsertAsync(new PermissionGrant(Guid.NewGuid(), IdentityPermissions.Users.Default, "R", name, Guid.NewGuid()), autoSave: true);
            await grants.InsertAsync(new PermissionGrant(Guid.NewGuid(), IdentityPermissions.Users.Default, "U", name), autoSave: true);
        });
        (await _roleAppService.CreateAsync(new IdentityRoleCreateDto { Name = name })).Name.ShouldBe(name);
    }

    [Fact]
    public async Task Rename_Commit_Should_Evict_Old_Grant_Cached_After_Immediate_Invalidation()
    {
        var oldName = $"cache-old-{Guid.NewGuid():N}";
        var newName = $"cache-new-{Guid.NewGuid():N}";
        var grants = GetRequiredService<IPermissionGrantRepository>();
        var manager = GetRequiredService<IPermissionManager>();
        var cache = GetRequiredService<IDistributedCache<PermissionGrantCacheItem>>();
        var permission = IdentityPermissions.Roles.Default;
        var key = PermissionGrantCacheItem.CalculateCacheKey(permission, "R", oldName);
        var grant = new PermissionGrant(Guid.NewGuid(), permission, "R", oldName);
        await WithUnitOfWorkAsync(() => grants.InsertAsync(grant, autoSave: true));
        await cache.SetAsync(key, new PermissionGrantCacheItem(true));

        await WithUnitOfWorkAsync(async () =>
        {
            await manager.UpdateProviderKeyAsync(await grants.GetAsync(grant.Id), newName);
            (await cache.GetAsync(key, considerUow: false)).ShouldBeNull();
            await cache.SetAsync(key, new PermissionGrantCacheItem(true), considerUow: false);
            (await cache.GetAsync(key, considerUow: false))!.IsGranted.ShouldBeTrue();
        });

        (await cache.GetAsync(key)).ShouldBeNull();
    }

    [Fact]
    public async Task UpdateAsync_Rename_Should_Cascade_RoleDataScope()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var oldName = $"rn-old-{suffix}";
        var newName = $"rn-new-{suffix}";
        var role = await CreateRoleAsync(oldName);
        await WithUnitOfWorkAsync(() => _roleDataScopeRepository.InsertAsync(
            new RoleDataScope(Guid.NewGuid(), oldName, DataScopeTypeEnum.SelfOnly), autoSave: true));

        await _roleAppService.UpdateAsync(role.Id, new IdentityRoleUpdateDto
        {
            Name = newName,
            IsDefault = false,
            IsPublic = false,
            ConcurrencyStamp = role.ConcurrencyStamp
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var renamedScope = await _roleDataScopeRepository.FirstOrDefaultAsync(x => x.RoleName == newName);
            renamedScope.ShouldNotBeNull();
            (await _roleDataScopeRepository.GetListAsync(x => x.RoleName == oldName)).Count.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Member_queries_should_search_duplicate_nicknames_within_each_membership()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var nickname = $"同名-{suffix}";
        var role = await CreateRoleAsync($"member-role-{suffix}");
        var departments = GetRequiredService<IOrganizationUnitAppService>();
        var department = await departments.CreateAsync(new CreateOrganizationUnitDto { DisplayName = $"成员-{suffix}" });
        var users = Enumerable.Range(0, 3).Select(i => new Volo.Abp.Identity.IdentityUser(
            Guid.NewGuid(), $"member-{suffix}-{i}", $"member-{suffix}-{i}@test.example")).ToArray();
        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var user in users)
            {
                user.SetProperty(UserNickname.PropertyName, nickname);
                (await _userManager.CreateAsync(user)).CheckErrors();
            }
            foreach (var user in users.Take(2))
            {
                (await _userManager.AddToRoleAsync(user, role.Name)).CheckErrors();
            }
        });
        await departments.AddMembersAsync(department.Id, [users[0].Id, users[2].Id]);

        var filter = new GridQueryInput { Keyword = nickname, MaxResultCount = 10 };
        var roleMembers = await _roleUserAppService.QueryAsync(role.Id, filter);
        roleMembers.Items.Select(x => x.Id).Order().ShouldBe(users.Take(2).Select(x => x.Id).Order());
        roleMembers.Items.ShouldAllBe(x => x.Nickname == nickname);
        var departmentMembers = await departments.QueryMembersAsync(department.Id, filter);
        departmentMembers.Items.Select(x => x.Id).Order().ShouldBe(new[] { users[0].Id, users[2].Id }.Order());
        departmentMembers.Items.ShouldAllBe(x => x.Nickname == nickname);
    }

    [Fact]
    public async Task Role_usage_deduplicates_sources_and_keeps_empty_departments_and_unfiltered_counts()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var role = await CreateRoleAsync($"usage-{suffix}");
        var departments = GetRequiredService<IOrganizationUnitAppService>();
        var people = Enumerable.Range(0, 4).Select(i => new Volo.Abp.Identity.IdentityUser(
            Guid.NewGuid(), $"usage-{suffix}-{i}", $"usage-{suffix}-{i}@test.example")).ToArray();
        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var person in people) (await _userManager.CreateAsync(person)).CheckErrors();
            foreach (var person in people.Take(2)) (await _userManager.AddToRoleAsync(person, role.Name)).CheckErrors();
            await GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", role.Name,
                [IdentityPermissions.Users.Default, EmployeeDirectoryPermissions.ManageDepartments]);
            await _roleDataScopeRepository.InsertAsync(new RoleDataScope(Guid.NewGuid(), role.Name,
                DataScopeTypeEnum.All, purpose: DataScopePurposeEnum.Employees));
        });
        using var current = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, people[0].Id.ToString()),
                new Claim(AbpClaimTypes.Role, role.Name)], "Testing")));
        var first = await departments.CreateAsync(new CreateOrganizationUnitDto { DisplayName = $"设计-{suffix}" });
        var second = await departments.CreateAsync(new CreateOrganizationUnitDto { DisplayName = $"研发-{suffix}" });
        var empty = await departments.CreateAsync(new CreateOrganizationUnitDto { DisplayName = $"空部门-{suffix}" });
        var direct = await _roleUserAppService.QueryUsageAsync(role.Id, new GridQueryInput { MaxResultCount = 1 });
        direct.TotalCount.ShouldBe(2);
        direct.DirectCount.ShouldBe(2);
        direct.HolderCount.ShouldBe(2);
        direct.Items.ShouldHaveSingleItem().IsDirect.ShouldBeTrue();
        direct.Items[0].DepartmentIds.ShouldBeEmpty();
        var noMatch = await _roleUserAppService.QueryUsageAsync(role.Id, new GridQueryInput { Keyword = "no-such-employee" });
        noMatch.TotalCount.ShouldBe(0);
        noMatch.HolderCount.ShouldBe(2);
        noMatch.DirectCount.ShouldBe(2);

        foreach (var unit in new[] { first, second, empty })
            await WithUnitOfWorkAsync(() => GetRequiredService<OrganizationUnitManager>()
                .AddRoleToOrganizationUnitAsync(role.Id, unit.Id));
        await departments.AddMembersAsync(first.Id, [people[0].Id, people[2].Id]);
        await departments.AddMembersAsync(second.Id, [people[0].Id]);

        var usage = await _roleUserAppService.QueryUsageAsync(role.Id, new GridQueryInput { MaxResultCount = 10 });
        usage.DirectCount.ShouldBe(2);
        usage.HolderCount.ShouldBe(3);
        usage.TotalCount.ShouldBe(3);
        usage.Departments.Length.ShouldBe(3);
        usage.Departments.ShouldContain(item => item.Id == empty.Id);
        var both = usage.Items.Single(item => item.Id == people[0].Id);
        both.IsDirect.ShouldBeTrue();
        both.DepartmentIds.Order().ShouldBe(new[] { first.Id, second.Id }.Order());
        usage.Items.Single(item => item.Id == people[1].Id).DepartmentIds.ShouldBeEmpty();
        usage.Items.Single(item => item.Id == people[2].Id).IsDirect.ShouldBeFalse();
        usage.Items.ShouldNotContain(item => item.Id == people[3].Id);
        var filtered = await _roleUserAppService.QueryUsageAsync(role.Id,
            new GridQueryInput { Keyword = people[2].UserName, MaxResultCount = 1 });
        filtered.TotalCount.ShouldBe(1);
        filtered.HolderCount.ShouldBe(3);
        filtered.Items.Single().DepartmentIds.ShouldBe(new[] { first.Id });
        await Should.ThrowAsync<EntityNotFoundException>(() =>
            _roleUserAppService.QueryUsageAsync(Guid.NewGuid(), new GridQueryInput()));
    }

    [Fact]
    public async Task GetRoleUsersAsync_Should_Return_Only_Members_Paged()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var role = await CreateRoleAsync($"ru-role-{suffix}");
        await CreateUsersInRoleAsync(role.Name!, suffix, 3);

        var page1 = await _roleUserAppService.GetListAsync(role.Id,
            new Volo.Abp.Application.Dtos.PagedAndSortedResultRequestDto
            {
                MaxResultCount = 2,
                SkipCount = 0,
                Sorting = "UserName"
            });

        page1.TotalCount.ShouldBe(3);
        page1.Items.Count.ShouldBe(2);
        page1.Items.Select(x => x.UserName).ShouldAllBe(x => x.StartsWith("ru-m"));

        var page2 = await _roleUserAppService.GetListAsync(role.Id,
            new Volo.Abp.Application.Dtos.PagedAndSortedResultRequestDto
            {
                MaxResultCount = 2,
                SkipCount = 2,
                Sorting = "UserName"
            });

        page2.Items.Count.ShouldBe(1);

        await Should.ThrowAsync<EntityNotFoundException>(() => _roleUserAppService.GetListAsync(
            Guid.NewGuid(), new Volo.Abp.Application.Dtos.PagedAndSortedResultRequestDto()));
    }
}
