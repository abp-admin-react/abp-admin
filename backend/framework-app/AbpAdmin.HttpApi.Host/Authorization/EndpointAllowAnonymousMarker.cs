using System;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AbpAdmin.Authorization;

public sealed class EndpointAllowAnonymousMarker : IAllowAnonymous, IFilterMetadata
{
    internal static void ApplyTo(ControllerModel controller, string[] controllerTypeNames)
    {
        if (Array.IndexOf(controllerTypeNames, controller.ControllerType.FullName) >= 0)
        {
            controller.Filters.Add(new EndpointAllowAnonymousMarker());
        }
    }
}
