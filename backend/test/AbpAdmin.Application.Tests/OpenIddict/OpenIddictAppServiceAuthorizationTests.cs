using System;
using System.Linq;
using System.Reflection;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Xunit;

namespace AbpAdmin.OpenIddict;

public class OpenIddictAppServiceAuthorizationTests
{
    private static AuthorizeAttribute[] AuthorizeOf(string methodName)
    {
        var method = typeof(OpenIddictApplicationAppService).GetMethod(
            methodName,
            BindingFlags.Public | BindingFlags.Instance,
            binder: null,
            types: methodName == nameof(OpenIddictApplicationAppService.UpdateAsync)
                ? new[] { typeof(Guid), typeof(UpdateOpenIddictApplicationDto) }
                : methodName == nameof(OpenIddictApplicationAppService.CreateAsync)
                    ? new[] { typeof(CreateOpenIddictApplicationDto) }
                    : new[] { typeof(Guid), typeof(UpdateOpenIddictApplicationTokenLifetimeDto) },
            modifiers: null);
        method.ShouldNotBeNull();
        return method.GetCustomAttributes<AuthorizeAttribute>(inherit: true).ToArray();
    }

    [Fact]
    public void Create_And_Update_Must_Require_ManagePermissions()
    {
        foreach (var name in new[] { nameof(OpenIddictApplicationAppService.CreateAsync), nameof(OpenIddictApplicationAppService.UpdateAsync) })
        {
            var policies = AuthorizeOf(name).Select(a => a.Policy).ToList();
            policies.ShouldContain(AbpAdminPermissions.OpenIddict.Applications.ManagePermissions,
                $"{name} 必须接上 ManagePermissions 门（客户端权限面改写授权）");
        }
    }

    [Fact]
    public void UpdateTokenLifetime_Must_Not_Require_ManagePermissions()
    {
        var policies = AuthorizeOf(nameof(OpenIddictApplicationAppService.UpdateTokenLifetimeAsync))
            .Select(a => a.Policy).ToList();
        policies.ShouldNotContain(AbpAdminPermissions.OpenIddict.Applications.ManagePermissions,
            "token lifetime 覆盖不碰权限面，保持纯生命周期管理授权");
    }
}
