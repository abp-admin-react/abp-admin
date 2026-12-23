using AbpAdmin.Localization;
using Volo.Abp.AspNetCore.Mvc;

namespace AbpAdmin.Controllers;

public abstract class AbpAdminController : AbpControllerBase
{
    protected AbpAdminController()
    {
        LocalizationResource = typeof(AbpAdminResource);
    }
}
