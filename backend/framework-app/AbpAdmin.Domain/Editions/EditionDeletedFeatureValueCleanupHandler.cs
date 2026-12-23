using System.Threading.Tasks;
using AbpAdmin.Features;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;

namespace AbpAdmin.Editions;

public class EditionDeletedFeatureValueCleanupHandler :
    ILocalEventHandler<EntityDeletedEventData<Edition>>,
    ITransientDependency
{
    private readonly FeatureValueCleanupService _featureValueCleanupService;

    public EditionDeletedFeatureValueCleanupHandler(
        FeatureValueCleanupService featureValueCleanupService)
    {
        _featureValueCleanupService = featureValueCleanupService;
    }

    public virtual async Task HandleEventAsync(EntityDeletedEventData<Edition> eventData)
    {
        await _featureValueCleanupService.DeleteAllAsync(
            Volo.Abp.Features.EditionFeatureValueProvider.ProviderName,
            eventData.Entity.Id.ToString());
    }
}
