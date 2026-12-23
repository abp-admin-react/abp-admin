using System.Linq;
using AbpAdmin.Biz.Template.Client.Controllers;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace AbpAdmin.Biz.Template.Client;

/// <summary>样例未实现租户隔离，关闭时必须移除控制器，否则生产环境仍能发现该路由。</summary>
public sealed class BizProjectClientControllerConvention : IApplicationModelConvention
{
    private readonly bool _enabled;

    public BizProjectClientControllerConvention(bool enabled)
    {
        _enabled = enabled;
    }

    public bool IsSampleEnabled => _enabled;

    public void Apply(ApplicationModel application)
    {
        if (_enabled)
        {
            return;
        }

        var controllers = application.Controllers
            .Where(controller => controller.ControllerType == typeof(BizProjectClientController))
            .ToList();

        foreach (var controller in controllers)
        {
            application.Controllers.Remove(controller);
        }
    }
}
