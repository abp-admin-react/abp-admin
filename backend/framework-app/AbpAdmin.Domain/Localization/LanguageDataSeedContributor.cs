using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace AbpAdmin.Localization;

public class LanguageDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly LanguageManager _languageManager;
    private readonly ICurrentTenant _currentTenant;

    public LanguageDataSeedContributor(
        LanguageManager languageManager,
        ICurrentTenant currentTenant)
    {
        _languageManager = languageManager;
        _currentTenant = currentTenant;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        if (_currentTenant.Id.HasValue)
        {
            return;
        }

        await _languageManager.SyncMissingFromStaticAsync(markDefaultIfNone: true);
    }
}
