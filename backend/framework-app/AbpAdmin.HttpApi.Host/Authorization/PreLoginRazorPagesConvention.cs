using System;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace AbpAdmin.Authorization;

public class PreLoginRazorPagesConvention : IPageRouteModelConvention, IPageApplicationModelConvention
{
    internal static readonly string[] AnonymousPageRoutes =
    [
        "Account/Login",
        "Account/LoginWith2fa",
        "Account/LoginWithRecoveryCode",
        "Account/TwoFactorVerification",
        "Account/Lockout",
        "Account/ForgotPassword",
        "Account/PasswordResetLinkSent",
        "Account/ResetPassword",
        "Account/Register",
        "Account/RegisterConfirmation",
        "Account/ConfirmEmail",
        "Account/LinkLogin",
        "Account/LinkLoginCallback",
        "Account/Logout",
        "Account/LoggedOut",
        "Account/AccessDenied",
    ];

    private static bool IsAnonymousPage(string path) =>
        Array.IndexOf(AnonymousPageRoutes, path.TrimStart('/')) >= 0;

    public void Apply(PageRouteModel routeModel)
    {
        if (!IsAnonymousPage(routeModel.ViewEnginePath))
        {
            return;
        }

        foreach (var selector in routeModel.Selectors)
        {
            selector.EndpointMetadata.Add(new EndpointAllowAnonymousMarker());
        }
    }

    public void Apply(PageApplicationModel page)
    {
        if (!IsAnonymousPage(page.ViewEnginePath))
        {
            return;
        }

        page.Filters.Add(new EndpointAllowAnonymousMarker());
    }
}
