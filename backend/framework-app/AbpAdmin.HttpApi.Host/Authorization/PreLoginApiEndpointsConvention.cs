using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace AbpAdmin.Authorization;

public class PreLoginApiEndpointsConvention : IControllerModelConvention
{
    private static readonly string[] AnonymousControllerTypeNames =
    [
        "Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations.AbpApplicationConfigurationController",
        "Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations.AbpApplicationLocalizationController",
        "Pages.Abp.MultiTenancy.AbpTenantController",

        "Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations.AbpApplicationConfigurationScriptController",
        "Volo.Abp.AspNetCore.Mvc.Localization.AbpApplicationLocalizationScriptController",
        "Volo.Abp.AspNetCore.Mvc.ProxyScripting.AbpServiceProxyScriptController",
    ];

    public void Apply(ControllerModel controller) =>
        EndpointAllowAnonymousMarker.ApplyTo(controller, AnonymousControllerTypeNames);
}
