using System.Threading.Tasks;
using AbpAdmin.DataDictionaries;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.Data;

namespace AbpAdmin.Controllers;

public class DataDictionaryTagTypesApplicationConfigurationContributor : IApplicationConfigurationContributor
{
    public Task ContributeAsync(ApplicationConfigurationContributorContext context)
    {
        context.ApplicationConfiguration.SetProperty("dataDictionaryTagTypes", DataDictionaryTagTypes.All);

        return Task.CompletedTask;
    }
}
