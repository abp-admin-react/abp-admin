using System;
using System.Threading.Tasks;
using Volo.Abp.Uow;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Services;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Tenants;

public class TenantActivationChecker : DomainService
{
    /// <summary>从宿主库核对真实租户。租户连接串可能指向不含租户目录的独立数据库。</summary>
    public async Task CheckAsync(Guid tenantId)
    {
        using var host = CurrentTenant.Change(null);
        using var unit = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>()
            .Begin(requiresNew: true, isTransactional: false);
        var tenant = await LazyServiceProvider.LazyGetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, includeDetails: false);
        if (tenant == null) throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.TenantIsPassive);
        Check(tenant);
        await unit.CompleteAsync();
    }

    public virtual void Check(Tenant tenant)
    {
        var state = tenant.GetProperty<TenantActivationStateEnum>(
            AbpAdminTenantConsts.ActivationStatePropertyName,
            TenantActivationStateEnum.Active);

        switch (state)
        {
            case TenantActivationStateEnum.Passive:
                throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.TenantIsPassive);
            case TenantActivationStateEnum.ActiveWithLimitedTime:
                var endDate = tenant.GetProperty<DateTime?>(
                    AbpAdminTenantConsts.ActivationEndDatePropertyName);
                if (endDate.HasValue && endDate.Value < Clock.Now)
                {
                    throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.TenantActivationExpired);
                }

                break;
        }
    }
}
