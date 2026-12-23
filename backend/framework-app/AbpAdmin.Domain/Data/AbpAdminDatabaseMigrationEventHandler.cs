using System.Threading.Tasks;
using AbpAdmin.DataDictionaries;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events.Distributed;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Data;

public class AbpAdminDatabaseMigrationEventHandler
    : IDistributedEventHandler<EntityCreatedEto<TenantEto>>, ITransientDependency
{
    private readonly DataDictionaryDataSeedContributor _handWrittenContributor;
    private readonly EnumDataDictionarySyncDataSeedContributor _syncContributor;
    private readonly ICurrentTenant _currentTenant;

    public AbpAdminDatabaseMigrationEventHandler(
        DataDictionaryDataSeedContributor handWrittenContributor,
        EnumDataDictionarySyncDataSeedContributor syncContributor,
        ICurrentTenant currentTenant)
    {
        _handWrittenContributor = handWrittenContributor;
        _syncContributor = syncContributor;
        _currentTenant = currentTenant;
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual async Task HandleEventAsync(EntityCreatedEto<TenantEto> eventData)
    {
        using (_currentTenant.Change(eventData.Entity.Id))
        {
            await _handWrittenContributor.SeedAsync(new DataSeedContext(eventData.Entity.Id));
            await _syncContributor.SeedAsync(new DataSeedContext(eventData.Entity.Id));
        }
    }
}
