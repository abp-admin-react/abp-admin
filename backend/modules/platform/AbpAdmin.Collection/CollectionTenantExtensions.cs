using AbpAdmin.Collection.Contracts;
using Volo.Abp;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Collection;

internal static class CollectionTenantExtensions
{
    internal static void AssertHost(this ICurrentTenant tenant)
    {
        if (tenant.Id != null)
        {
            throw new BusinessException(CollectionErrorCodes.HostOnly);
        }
    }
}
