using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.MultiTenancy;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Roles;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

/// <summary>保护尚未建角色的首次初始化。此时还没有可用于串行化的角色行。</summary>
public interface IAdminRoleSeedLock
{
    Task AcquireAsync();
}

public class AbpAdminPermissionDataSeedContributor(
    IIdentityDataSeeder identity, IIdentityRoleRepository roles, IPermissionGrantRepository existing,
    IPermissionDefinitionManager definitions, IPermissionDataSeeder grants,
    ICurrentTenant tenant, IUnitOfWorkManager units, ITenantRepository tenants,
    IRolePermissionTarget target, IAdminRoleSeedLock seedLock, EmployeeRegistry employeeRegistry, IDataFilter<IMultiTenant> tenantFilter)
    : IdentityDataSeedContributor(identity)
{
    public override Task SeedAsync(DataSeedContext context) => SynchronizeAsync(context.TenantId, context);

    /// <summary>无表结构变更的部署也同步各端已有角色。此路径没有初始化口令，绝不新建账号。</summary>
    public async Task UpgradeExistingAdministratorsAsync()
    {
        await SynchronizeAsync(null, null);
        if (MultiTenancyConsts.IsEnabled)
        {
            foreach (var item in await tenants.GetListAsync(includeDetails: false))
                await SynchronizeAsync(item.Id, null);
        }
    }

    private async Task SynchronizeAsync(Guid? tenantId, DataSeedContext? context)
    {
        if (tenant.Id.HasValue && tenantId != tenant.Id)
            throw new InvalidOperationException("管理员初始化与当前租户不一致。");

        using var scope = tenant.Change(tenantId);
        using var filter = tenantFilter.Enable();
        using var work = units.Begin(requiresNew: context == null || units.Current?.Options.IsTransactional == false,
            isTransactional: true);
        var name = AbpRoleConsts.AdminRoleName;
        var normalized = name.ToUpperInvariant();
        if (context != null) await seedLock.AcquireAsync();
        var login = tenantId.HasValue
            ? context?[AdminUserNamePropertyName] as string ?? AdminUserNameDefaultValue
            : EmployeeRegistry.PlatformLogin;
        var wasCreated = false;
        var role = await roles.FindByNormalizedNameAsync(normalized);
        if (role == null && context != null)
        {
            if ((await existing.GetListAsync(RolePermissionValueProvider.ProviderName, name)).Count != 0)
                throw new InvalidOperationException("存在无对应角色的管理员授权，请先核对其归属。");

            using var permission = AllowBootstrap(units.Current!);
            var created = await IdentityDataSeeder.SeedAsync(
                context[AdminEmailPropertyName] as string ?? AdminEmailDefaultValue,
                context[AdminPasswordPropertyName] as string ?? AdminPasswordDefaultValue,
                tenantId, login);
            if (!created.CreatedAdminUser || !created.CreatedAdminRole)
                throw new InvalidOperationException("管理员账号或角色已存在，请先核对其归属。");
            await work.SaveChangesAsync();
            wasCreated = true;
            role = await roles.FindByNormalizedNameAsync(normalized)
                ?? throw new InvalidOperationException("未找到刚创建的管理员角色。");
        }

        if (role is { IsStatic: true, IsDefault: false } && role.TenantId == tenantId && role.Name == name)
        {
            var locked = await target.LockAsync(role.Id, name, forUpdate: true);
            if (locked.IsDefault) throw new InvalidOperationException("管理员角色不能自动分配给所有新用户。");
            using var permission = AllowBootstrap(units.Current!);
            await employeeRegistry.EnsureBuiltInAsync(role, login, wasCreated);
            var side = tenant.GetMultiTenancySide();
            var names = (await definitions.GetPermissionsAsync())
                .Where(p => p.IsGrantedToAdminByDefault(side))
                .Select(p => p.Name).ToArray();
            await grants.SeedAsync(RolePermissionValueProvider.ProviderName, name, names, tenantId);
            await work.SaveChangesAsync();
        }
        else
        {
            await employeeRegistry.RejectAmbiguousRoleAsync(role?.Id, login);
        }
        await work.CompleteAsync();
    }

    private static IDisposable AllowBootstrap(IUnitOfWork unit)
    {
        unit.Items[EmployeeRegistry.BootstrapKey] = true;
        return new Volo.Abp.DisposeAction(() => unit.Items.Remove(EmployeeRegistry.BootstrapKey));
    }
}
