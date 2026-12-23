using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Services;
using Volo.Abp.DependencyInjection;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Editions;

public class EditionTenantManager : DomainService, ITransientDependency
{
    private readonly ITenantRepository _tenantRepository;

    public EditionTenantManager(ITenantRepository tenantRepository)
    {
        _tenantRepository = tenantRepository;
    }

    public virtual async Task<List<Tenant>> GetTenantsInEditionAsync(Guid editionId)
    {
        var tenants = await _tenantRepository.GetListAsync();
        return tenants.Where(tenant => IsInEdition(tenant, editionId)).ToList();
    }

    public virtual async Task<int> CountTenantsInEditionAsync(Guid editionId)
    {
        var tenants = await _tenantRepository.GetListAsync();
        return tenants.Count(tenant => IsInEdition(tenant, editionId));
    }

    private static bool IsInEdition(Tenant tenant, Guid editionId)
    {
        return tenant.ExtraProperties.TryGetValue(EditionConsts.TenantEditionPropertyName, out var value) &&
               value?.ToString() == editionId.ToString();
    }
}
