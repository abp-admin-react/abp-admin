using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

public class DemoIdentitySeedContributor(
    IConfiguration configuration, ILogger<DemoIdentitySeedContributor> logger,
    IUnitOfWorkManager units, ICurrentTenant currentTenant, IGuidGenerator guids,
    ITenantRepository tenants, ITenantManager tenantManager, ITenantNormalizer tenantNormalizer,
    IdentityRoleManager roles, IdentityUserManager users,
    IOrganizationUnitRepository departments, OrganizationUnitManager departmentManager,
    IPermissionGrantRepository grants, IPermissionDataSeeder permissionSeeder,
    EmployeeRegistry employees, AbpAdminPermissionDataSeedContributor adminBootstrap) : IDataSeedContributor, ITransientDependency
{
    private const string DemoPassword = "1q2w3E*";

    private static readonly string[] ReviewPermissions =
        ["Finance.Ledger.View", "Finance.Voucher.View", "Finance.Adjust.Approve", "Finance.Adjust.Reject"];

    private static readonly (string Name, string Remark, string[] Permissions)[] HostRoles =
    [
        ("fin-accountant", "财务操作演示，可管理科目、执行对账、红冲凭证和处理调账。",
        [
            "Finance.Ledger.View", "Finance.Voucher.View", "Finance.Voucher.Reverse",
            "Finance.Adjust.Create", "Finance.Adjust.Submit", "Finance.Adjust.Approve",
            "Finance.Adjust.Reject", "Finance.Adjust.Reverse", "Finance.Account.Manage",
            "Finance.Reconcile.Run", "Finance.Period.View"
        ]),
        ("fin-boss", "财务审批演示，可查看账簿和凭证并审批调账。", ReviewPermissions),
        ("fin-viewer", "财务查看演示，只读。",
            ["Finance.Ledger.View", "Finance.Voucher.View", "Finance.BizDoc.View", "Finance.Balance.View"]),
        ("dept-manager", "部门管理演示，可查看部门和用户。", ["AbpAdmin.OrganizationUnits", "AbpIdentity.Users"]),
        ("employee", "普通员工演示，用于对比部门继承和直接分配角色。", [])
    ];

    private static readonly (string Name, string? Parent)[] HostDepartments =
    [
        ("演示集团", null), ("董事会", "演示集团"), ("技术中心", "演示集团"),
        ("研发部", "技术中心"), ("运维部", "技术中心"), ("财务中心", "演示集团"), ("市场部", "演示集团")
    ];

    private static readonly (string UserName, string DisplayName, string? Role, string[] Departments)[] HostUsers =
    [
        ("fin-viewer", "财务查看（只读）", "fin-viewer", []),
        ("zhang.cto", "张智（演示：CTO·跨部门）", "dept-manager", ["技术中心", "研发部"]),
        ("li.dev", "李工（演示：角色来自部门）", null, ["研发部"]),
        ("wang.fm", "王财（演示：财务经理·复用财务角色）", "fin-accountant", ["财务中心"]),
        ("zhao.mkt", "赵营销（演示：直接给角色对照）", "employee", ["市场部"])
    ];

    public async Task SeedAsync(DataSeedContext context)
    {
        if (context.TenantId != null || currentTenant.Id != null ||
            !string.Equals(configuration["App:SeedDemoData"], "true", StringComparison.OrdinalIgnoreCase))
            return;

        using var work = units.Begin(requiresNew: units.Current?.Options.IsTransactional == false, isTransactional: true);
        if (await tenants.FindByNameAsync(tenantNormalizer.NormalizeName("demo")) != null)
        {
            await work.CompleteAsync();
            return;
        }
        if (await HasHostConflictAsync())
        {
            logger.LogWarning("演示账号、部门、角色或同名授权已存在，跳过整套身份演示数据。");
            await work.CompleteAsync();
            return;
        }

        logger.LogWarning("App:SeedDemoData=true 将创建使用公开演示口令的可登录账号，仅限演示环境。");
        await SeedOrgComboDemoAsync();
        await CreateDemoTenantAsync();
        await work.CompleteAsync();
    }

    private async Task<bool> HasHostConflictAsync()
    {
        foreach (var role in HostRoles)
        {
            if (await roles.RoleExistsAsync(role.Name) ||
                (await grants.GetListAsync(RolePermissionValueProvider.ProviderName, role.Name)).Count != 0)
                return true;
        }
        foreach (var user in HostUsers)
        {
            if (await users.FindByNameAsync(user.UserName) != null ||
                await users.FindByEmailAsync(user.UserName + "@demo.local") != null)
                return true;
        }
        var existing = await departments.GetListAsync();
        return existing.Any(ou => HostDepartments.Any(d => d.Name == ou.DisplayName));
    }

    private async Task SeedOrgComboDemoAsync()
    {
        foreach (var role in HostRoles)
            await CreateRoleAsync(role.Name, role.Remark, role.Permissions);

        var created = new Dictionary<string, OrganizationUnit>();
        foreach (var (name, parent) in HostDepartments)
        {
            var department = new OrganizationUnit(guids.Create(), name, parent == null ? null : created[parent].Id);
            await departmentManager.CreateAsync(department);
            await units.Current!.SaveChangesAsync();
            created.Add(name, department);
        }

        var employee = await roles.FindByNameAsync("employee");
        await departmentManager.AddRoleToOrganizationUnitAsync(employee!.Id, created["研发部"].Id);
        foreach (var (userName, displayName, role, memberships) in HostUsers)
        {
            var user = await CreateUserAsync(userName, displayName, role);
            foreach (var name in memberships)
                await users.AddToOrganizationUnitAsync(user.Id, created[name].Id);
        }
    }

    private async Task CreateDemoTenantAsync()
    {
        var tenant = await tenantManager.CreateAsync("demo");
        await tenants.InsertAsync(tenant, autoSave: true);
        using var scope = currentTenant.Change(tenant.Id);
        await adminBootstrap.SeedAsync(new DataSeedContext(tenant.Id)
            .WithProperty(IdentityDataSeedContributor.AdminEmailPropertyName, "admin@demo.local")
            .WithProperty(IdentityDataSeedContributor.AdminPasswordPropertyName, DemoPassword));
        var admin = await users.FindByNameAsync(IdentityDataSeedContributor.AdminUserNameDefaultValue)
            ?? throw new InvalidOperationException("演示租户管理员创建失败。");
        admin.Name = "demo 租户管理员";
        (await users.UpdateAsync(admin)).CheckErrors();

        await CreateRoleAsync("fin-ops", "财务操作演示，可创建和提交调账。",
            ["Finance.Ledger.View", "Finance.Voucher.View", "Finance.Adjust.Create", "Finance.Adjust.Submit"]);
        await CreateRoleAsync("fin-boss", "财务审批演示，可审批和驳回调账。", ReviewPermissions);
        await CreateUserAsync("fin-ops", "演示：财务操作员", "fin-ops");
        await CreateUserAsync("fin-boss", "演示：财务审批人", "fin-boss");
    }

    private async Task CreateRoleAsync(string name, string remark, string[] permissions)
    {
        var role = new IdentityRole(guids.Create(), name, currentTenant.Id) { IsDefault = false };
        role.SetProperty(RoleRemarkConsts.PropertyName, remark);
        (await roles.CreateAsync(role)).CheckErrors();
        if (permissions.Length > 0)
            await permissionSeeder.SeedAsync(RolePermissionValueProvider.ProviderName, name, permissions, currentTenant.Id);
    }

    private async Task<IdentityUser> CreateUserAsync(string name, string displayName, string? role)
    {
        var user = new IdentityUser(guids.Create(), name, name + "@demo.local", currentTenant.Id) { Name = displayName };
        (await users.CreateAsync(user, DemoPassword)).CheckErrors();
        await employees.EnrollAsync(user.Id);
        if (role != null)
            (await users.AddToRoleAsync(user, role)).CheckErrors();
        return user;
    }
}
