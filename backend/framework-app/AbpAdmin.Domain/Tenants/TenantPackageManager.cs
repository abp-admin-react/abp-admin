using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.DependencyInjection;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Tenants;

public class TenantPackageManager : DomainService, ITransientDependency
{
    private readonly IRepository<TenantPackage, Guid> _tenantPackageRepository;

    public TenantPackageManager(IRepository<TenantPackage, Guid> tenantPackageRepository)
    {
        _tenantPackageRepository = tenantPackageRepository;
    }

    public static void SetSource(Tenant tenant, Guid? packageId)
    {
        if (packageId.HasValue)
            tenant.ExtraProperties[AbpAdminTenantConsts.PackageIdPropertyName] = packageId.Value.ToString();
        else
            tenant.ExtraProperties.Remove(AbpAdminTenantConsts.PackageIdPropertyName);
    }

    public async Task<HashSet<Guid>?> GetPackageMenuIdsAsync(Guid? packageId)
    {
        if (!packageId.HasValue) return null;

        using var host = CurrentTenant.Change(null);
        var query = await _tenantPackageRepository.GetQueryableAsync();
        var package = await AsyncExecuter.FirstOrDefaultAsync(query.Where(x => x.Id == packageId.Value)
            .Select(x => new { x.Name, Menus = x.Menus.Select(m => m.TemplateMenuId).ToList() }));
        if (package == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageNotFound)
                .WithData("Id", packageId);
        }

        if (package.Menus.Count == 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageMenusEmpty)
                .WithData("Name", package.Name);
        }

        return package.Menus.ToHashSet();
    }
}
