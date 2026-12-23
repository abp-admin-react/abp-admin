using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace AbpAdmin.Authorization;

public class OpenIddictConnectEndpointsConvention : IControllerModelConvention
{
    private static readonly string[] AnonymousControllerTypeNames =
    [
        "Volo.Abp.OpenIddict.Controllers.TokenController",
        "Volo.Abp.OpenIddict.Controllers.AuthorizeController",
        "Volo.Abp.OpenIddict.Controllers.LogoutController",
    ];

    public void Apply(ControllerModel controller) =>
        EndpointAllowAnonymousMarker.ApplyTo(controller, AnonymousControllerTypeNames);
}
