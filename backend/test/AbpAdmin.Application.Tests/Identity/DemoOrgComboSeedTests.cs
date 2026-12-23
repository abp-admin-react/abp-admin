using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Identity;

public abstract class DemoOrgComboSeedTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IIdentityUserRepository _users;
    private readonly IIdentityRoleRepository _roles;
    private readonly IOrganizationUnitRepository _ous;
    private readonly OrganizationUnitManager _ouManager;
    private readonly IdentityUserManager _userManager;

    private DemoIdentitySeedContributor Demo(string? enabled = "true")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        if (enabled != null) configuration["App:SeedDemoData"] = enabled;
        return ActivatorUtilities.CreateInstance<DemoIdentitySeedContributor>(ServiceProvider, configuration);
    }

    private async Task SeedTwiceAsync()
    {
        var demo = Demo();
        await demo.SeedAsync(new DataSeedContext());
        await demo.SeedAsync(new DataSeedContext());
    }

    protected DemoOrgComboSeedTests()
    {
        _users = GetRequiredService<IIdentityUserRepository>();
        _roles = GetRequiredService<IIdentityRoleRepository>();
        _ous = GetRequiredService<IOrganizationUnitRepository>();
        _ouManager = GetRequiredService<OrganizationUnitManager>();
        _userManager = GetRequiredService<IdentityUserManager>();
    }

    [Fact]
    public async Task Requires_Explicit_Opt_In_At_Host()
    {
        foreach (var setting in new string?[] { null, "false", "yes" })
            await Demo(setting).SeedAsync(new DataSeedContext());
        await Demo().SeedAsync(new DataSeedContext(Guid.NewGuid()));
        (await GetRequiredService<ITenantRepository>().FindByNameAsync("DEMO")).ShouldBeNull();
        (await _users.FindByNormalizedUserNameAsync("FIN-VIEWER")).ShouldBeNull();
        (await _roles.FindByNormalizedNameAsync("FIN-ACCOUNTANT")).ShouldBeNull();
        (await _ous.GetListAsync()).ShouldNotContain(ou => ou.DisplayName == "演示集团");
    }

    [Fact]
    public async Task Finance_Uses_Nondefault_Roles_And_Org_Roles_Have_No_Finance_Access()
    {
        await SeedTwiceAsync();
        var grants = GetRequiredService<IPermissionGrantRepository>();
        async Task CheckFinanceRoleAsync(string name, string[] expected)
        {
            var role = await _roles.FindByNormalizedNameAsync(name.ToUpperInvariant());
            role.ShouldNotBeNull();
            role.IsDefault.ShouldBeFalse();
            var user = await _userManager.FindByNameAsync(name);
            user.ShouldNotBeNull();
            (await _users.GetUserIdListByRoleIdAsync(role.Id)).ShouldBe([user.Id]);
            (await grants.GetListAsync("U", user.Id.ToString())).ShouldBeEmpty();
            (await grants.GetListAsync("R", name)).Select(g => g.Name).ShouldBe(expected, ignoreOrder: true);
        }

        await CheckFinanceRoleAsync("fin-viewer",
            ["Finance.Ledger.View", "Finance.Voucher.View", "Finance.BizDoc.View", "Finance.Balance.View"]);
        (await grants.GetListAsync("R", "employee")).ShouldBeEmpty();
        (await grants.GetListAsync("R", "dept-manager")).Select(g => g.Name)
            .ShouldBe(["AbpAdmin.OrganizationUnits", "AbpIdentity.Users"], ignoreOrder: true);
        (await _roles.FindByNormalizedNameAsync("FIN-OPS")).ShouldBeNull();
        var tenant = await GetRequiredService<ITenantRepository>().FindByNameAsync("DEMO");
        using var scope = GetRequiredService<ICurrentTenant>().Change(tenant!.Id);
        await CheckFinanceRoleAsync("fin-ops",
            ["Finance.Ledger.View", "Finance.Voucher.View", "Finance.Adjust.Create", "Finance.Adjust.Submit"]);
        await CheckFinanceRoleAsync("fin-boss",
            ["Finance.Ledger.View", "Finance.Voucher.View", "Finance.Adjust.Approve", "Finance.Adjust.Reject"]);
        (await _roles.FindByNormalizedNameAsync("FIN-VIEWER")).ShouldBeNull();
    }

    [Fact]
    public async Task Demo_Admin_Uses_Role_Grants_Only_And_Receives_The_Same_Upgrade_As_Other_Tenants()
    {
        var demo = Demo();
        var tenants = GetRequiredService<ITenantRepository>();
        var current = GetRequiredService<ICurrentTenant>();
        var grants = GetRequiredService<IPermissionGrantRepository>();
        await WithUnitOfWorkAsync(() => demo.SeedAsync(new DataSeedContext()));
        var tenant = await tenants.FindByNameAsync("DEMO");
        tenant.ShouldNotBeNull();
        using (current.Change(tenant.Id))
        {
            var admin = await _userManager.FindByNameAsync("admin");
            admin.ShouldNotBeNull();
            admin.Name.ShouldBe("demo 租户管理员");
            admin.Email.ShouldBe("admin@demo.local");
            (await _userManager.CheckPasswordAsync(admin, "1q2w3E*")).ShouldBeTrue();
            (await _userManager.IsInRoleAsync(admin, "admin")).ShouldBeTrue();
            (await grants.GetListAsync("U", admin.Id.ToString())).ShouldBeEmpty();
            var initial = await grants.GetListAsync("R", "admin");
            initial.ShouldContain(g => g.Name == IdentityPermissions.Roles.ManagePermissions);
            await grants.DeleteManyAsync(initial, autoSave: true);
        }

        await WithUnitOfWorkAsync(() => demo.SeedAsync(new DataSeedContext()));
        using (current.Change(tenant.Id))
        {
            await GetRequiredService<AbpAdminPermissionDataSeedContributor>().SeedAsync(new DataSeedContext(tenant.Id));
            var admin = await _userManager.FindByNameAsync("admin");
            (await grants.GetListAsync("R", "admin"))
                .ShouldContain(g => g.Name == IdentityPermissions.Roles.ManagePermissions);
            (await grants.GetListAsync("U", admin!.Id.ToString())).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Rerun_Leaves_Manually_Removed_Memberships_Alone()
    {
        await Demo().SeedAsync(new DataSeedContext());
        var tenant = await GetRequiredService<ITenantRepository>().FindByNameAsync("DEMO");
        var current = GetRequiredService<ICurrentTenant>();
        var employee = await _roles.FindByNormalizedNameAsync("EMPLOYEE");
        var rd = (await _ous.GetListAsync()).Single(ou => ou.DisplayName == "研发部");
        await WithUnitOfWorkAsync(async () =>
        {
            var li = await _userManager.FindByNameAsync("li.dev");
            await _ouManager.RemoveRoleFromOrganizationUnitAsync(employee!.Id, rd.Id);
            await _userManager.RemoveFromOrganizationUnitAsync(li!, rd);
        });
        using (current.Change(tenant!.Id))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var ops = await _userManager.FindByNameAsync("fin-ops");
                (await _userManager.RemoveFromRoleAsync(ops!, "fin-ops")).Succeeded.ShouldBeTrue();
            });
        }
        await Demo().SeedAsync(new DataSeedContext());
        (await _ous.GetRolesAsync(rd)).ShouldNotContain(role => role.Id == employee!.Id);
        (await _userManager.GetOrganizationUnitsAsync((await _userManager.FindByNameAsync("li.dev"))!))
            .ShouldNotContain(ou => ou.Id == rd.Id);
        using (current.Change(tenant.Id))
        {
            var ops = await _userManager.FindByNameAsync("fin-ops");
            (await _userManager.IsInRoleAsync(ops!, "fin-ops")).ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData("user")]
    [InlineData("role")]
    [InlineData("orphan")]
    public async Task Existing_Host_Identities_And_Orphaned_Grants_Are_Not_Used_By_Demo(string conflict)
    {
        var grants = GetRequiredService<IPermissionGrantRepository>();
        if (conflict == "user")
        {
            var user = new IdentityUser(Guid.NewGuid(), "wang.fm", "existing@example.com");
            (await _userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();
        }
        else if (conflict == "role")
        {
            var role = new IdentityRole(Guid.NewGuid(), "employee") { IsDefault = false };
            (await GetRequiredService<IdentityRoleManager>().CreateAsync(role)).Succeeded.ShouldBeTrue();
        }
        else
        {
            await WithUnitOfWorkAsync(() => GetRequiredService<IPermissionDataSeeder>()
                .SeedAsync("R", "fin-viewer", [IdentityPermissions.Roles.ManagePermissions]));
        }

        await Demo().SeedAsync(new DataSeedContext());
        (await GetRequiredService<ITenantRepository>().FindByNameAsync("DEMO")).ShouldBeNull();
        (await _roles.FindByNormalizedNameAsync("FIN-VIEWER")).ShouldBeNull();
        (await _userManager.FindByNameAsync("li.dev")).ShouldBeNull();
        (await grants.GetListAsync("R", "employee")).ShouldBeEmpty();
        if (conflict == "user")
        {
            var user = await _userManager.FindByNameAsync("wang.fm");
            user!.Email.ShouldBe("existing@example.com");
            (await _userManager.GetRolesAsync(user)).ShouldBeEmpty();
            (await _userManager.GetOrganizationUnitsAsync(user)).ShouldBeEmpty();
        }
        if (conflict == "orphan")
            (await grants.GetListAsync("R", "fin-viewer")).Single().Name.ShouldBe(IdentityPermissions.Roles.ManagePermissions);
    }

    [Fact]
    public async Task Old_Demo_Tenant_Keeps_Existing_Direct_Grants_Without_New_Roles()
    {
        var tenant = await GetRequiredService<ITenantManager>().CreateAsync("demo");
        await GetRequiredService<ITenantRepository>().InsertAsync(tenant, autoSave: true);
        var current = GetRequiredService<ICurrentTenant>();
        var id = Guid.NewGuid();
        using (current.Change(tenant.Id))
        {
            var user = new IdentityUser(id, "fin-ops", "fin-ops@demo.local", tenant.Id);
            (await _userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();
            await WithUnitOfWorkAsync(() => GetRequiredService<IPermissionDataSeeder>()
                .SeedAsync("U", id.ToString(), ["Finance.Ledger.View"], tenant.Id));
        }
        await Demo().SeedAsync(new DataSeedContext());
        (await _userManager.FindByNameAsync("fin-viewer")).ShouldBeNull();
        using (current.Change(tenant.Id))
        {
            (await _roles.FindByNormalizedNameAsync("FIN-OPS")).ShouldBeNull();
            (await _userManager.FindByNameAsync("fin-boss")).ShouldBeNull();
            var direct = await GetRequiredService<IPermissionGrantRepository>().GetListAsync("U", id.ToString());
            direct.Single().Name.ShouldBe("Finance.Ledger.View");
        }
    }

    [Fact]
    public async Task Rerunning_Demo_Does_Not_Restore_Revoked_Finance_Operations()
    {
        await SeedTwiceAsync();
        var repository = GetRequiredService<IPermissionGrantRepository>();
        string[] operations = ["Finance.Account.Manage", "Finance.Voucher.Reverse"];
        var initial = await repository.GetListAsync(operations, "R", "fin-accountant");
        initial.Select(g => g.Name).ShouldBe(operations, ignoreOrder: true);
        (await repository.GetListAsync(operations, "R", "fin-boss")).ShouldBeEmpty();
        await repository.DeleteManyAsync(initial, autoSave: true);
        await SeedTwiceAsync();
        (await repository.GetListAsync(operations, "R", "fin-accountant")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Org_Tree_And_Ou_Role_Binding_Should_Be_Seeded()
    {
        await SeedTwiceAsync();
        var all = await _ous.GetListAsync();
        var byName = all.ToDictionary(x => x.DisplayName);
        byName.ContainsKey("演示集团").ShouldBeTrue();
        byName.ContainsKey("研发部").ShouldBeTrue();

        var rd = byName["研发部"];
        rd.ParentId.ShouldBe(byName["技术中心"].Id);

        var employee = await _roles.FindByNormalizedNameAsync("EMPLOYEE");
        employee.ShouldNotBeNull();
        var rdRoles = await _ous.GetRolesAsync(rd);
        rdRoles.ShouldContain(x => x.Id == employee.Id);
    }

    [Fact]
    public async Task Li_Dev_Has_No_Direct_Role_But_Inherits_Employee_From_Rd_Ou()
    {
        await SeedTwiceAsync();
        var li = await _users.FindByNormalizedUserNameAsync("LI.DEV");
        li.ShouldNotBeNull();

        var employeeRole = await _roles.FindByNormalizedNameAsync("EMPLOYEE");
        employeeRole.ShouldNotBeNull();
        var directEmployeeUserIds = await _users.GetUserIdListByRoleIdAsync(employeeRole.Id);
        directEmployeeUserIds.ShouldNotContain(li.Id, "李工无直接角色分配——employee 来自研发部 OU 绑定");
        var zhao = await _users.FindByNormalizedUserNameAsync("ZHAO.MKT");
        directEmployeeUserIds.ShouldContain(zhao.Id, "赵营销是直接分配对照组");
        (await _userManager.GetRolesAsync(li)).ShouldContain("employee", "OU 绑定角色的解析证据");

        var ousOfLi = await _userManager.GetOrganizationUnitsAsync(li);
        ousOfLi.ShouldContain(x => x.DisplayName == "研发部");

    }

    [Fact]
    public async Task Zhang_Multi_Ou_Wang_Reuse_Finance_Role_Zhao_Direct_Employee()
    {
        await SeedTwiceAsync();
        var zhang = await _users.FindByNormalizedUserNameAsync("ZHANG.CTO");
        zhang.ShouldNotBeNull();
        var ousOfZhang = await _userManager.GetOrganizationUnitsAsync(zhang);
        ousOfZhang.Select(x => x.DisplayName).ShouldContain("技术中心");
        ousOfZhang.Select(x => x.DisplayName).ShouldContain("研发部");
        (await _userManager.IsInRoleAsync(zhang, "dept-manager")).ShouldBeTrue();

        var wang = await _users.FindByNormalizedUserNameAsync("WANG.FM");
        wang.ShouldNotBeNull();
        (await _userManager.IsInRoleAsync(wang, "fin-accountant")).ShouldBeTrue();

        var zhao = await _users.FindByNormalizedUserNameAsync("ZHAO.MKT");
        zhao.ShouldNotBeNull();
        (await _userManager.IsInRoleAsync(zhao, "employee")).ShouldBeTrue();
    }
}
