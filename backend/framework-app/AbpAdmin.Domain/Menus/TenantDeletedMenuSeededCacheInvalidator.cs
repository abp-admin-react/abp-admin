using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Menus;

public class TenantDeletedMenuSeededCacheInvalidator :
    ILocalEventHandler<EntityDeletedEventData<Tenant>>,
    ITransientDependency
{
    public virtual Task HandleEventAsync(EntityDeletedEventData<Tenant> eventData)
    {
        MenuManager.ClearSeededCheckCache(eventData.Entity.Id);
        return Task.CompletedTask;
    }
}
