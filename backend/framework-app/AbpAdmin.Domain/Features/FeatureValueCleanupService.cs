using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.FeatureManagement;

namespace AbpAdmin.Features;

public class FeatureValueCleanupService : ITransientDependency
{
    private readonly IFeatureValueRepository _featureValueRepository;
    private readonly IFeatureManagementStore _featureManagementStore;

    public FeatureValueCleanupService(
        IFeatureValueRepository featureValueRepository,
        IFeatureManagementStore featureManagementStore)
    {
        _featureValueRepository = featureValueRepository;
        _featureManagementStore = featureManagementStore;
    }

    public virtual async Task DeleteAllAsync(string providerName, string providerKey)
    {
        var featureValues = await _featureValueRepository.GetListAsync(providerName, providerKey);

        foreach (var featureValue in featureValues)
        {
            await _featureManagementStore.DeleteAsync(
                featureValue.Name,
                featureValue.ProviderName,
                featureValue.ProviderKey);
        }
    }
}
