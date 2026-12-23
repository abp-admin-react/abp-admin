using System.Threading.Tasks;
using Microsoft.AspNetCore.RequestLocalization;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Localization;
using Volo.Abp.Localization.External;

namespace AbpAdmin.HttpApi.ClientErrors.Localization;

[Dependency(ReplaceServices = true)]
[ExposeServices(
    typeof(IAbpApplicationLocalizationAppService),
    typeof(AbpApplicationLocalizationAppService),
    typeof(ClientErrorApplicationLocalizationAppService))]
public class ClientErrorApplicationLocalizationAppService : AbpApplicationLocalizationAppService
{
    private readonly PublicLocalizationViewFilter _filter;

    public ClientErrorApplicationLocalizationAppService(
        IExternalLocalizationStore externalLocalizationStore,
        IOptions<AbpLocalizationOptions> localizationOptions,
        AbpRequestCultureResolver requestCultureResolver,
        PublicLocalizationViewFilter filter)
        : base(externalLocalizationStore, localizationOptions, requestCultureResolver)
    {
        _filter = filter;
    }

    public override async Task<ApplicationLocalizationDto> GetAsync(ApplicationLocalizationRequestDto input)
    {
        var dto = await base.GetAsync(input);
        return _filter.FilterLocalization(dto);
    }
}
