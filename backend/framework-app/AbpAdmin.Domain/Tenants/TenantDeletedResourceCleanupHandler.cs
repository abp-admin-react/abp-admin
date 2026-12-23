using System.Threading.Tasks;
using AbpAdmin.Features;
using AbpAdmin.Menus;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Tenants;

public class TenantDeletedResourceCleanupHandler :
    ILocalEventHandler<EntityDeletedEventData<Tenant>>,
    ITransientDependency
{
    private readonly FeatureValueCleanupService _featureValueCleanupService;
    private readonly MenuManager _menuManager;
    private readonly ICurrentTenant _currentTenant;

    public TenantDeletedResourceCleanupHandler(
        FeatureValueCleanupService featureValueCleanupService,
        MenuManager menuManager,
        ICurrentTenant currentTenant)
    {
        _featureValueCleanupService = featureValueCleanupService;
        _menuManager = menuManager;
        _currentTenant = currentTenant;
    }

    public virtual async Task HandleEventAsync(EntityDeletedEventData<Tenant> eventData)
    {
        var tenantId = eventData.Entity.Id;

        await _featureValueCleanupService.DeleteAllAsync(
            Volo.Abp.Features.TenantFeatureValueProvider.ProviderName,
            tenantId.ToString());

        using (_currentTenant.Change(tenantId))
        {
            await _menuManager.DeleteTenantMenusAsync(tenantId);
        }
    }
}
