using System.Threading;
using AbpAdmin.Localization;
using Microsoft.AspNetCore.Http;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Validation;

namespace AbpAdmin;

public abstract class AbpAdminAppService : ApplicationService
{
    protected AbpAdminAppService()
    {
        LocalizationResource = typeof(AbpAdminResource);
    }

    private protected void ValidateSorting(string? sorting, string[] allowedFields)
    {
        if (!SortingWhitelist.IsValid(sorting, allowedFields))
        {
            throw new AbpValidationException(L["AbpAdmin:InvalidSorting", sorting ?? string.Empty]);
        }
    }

    protected CancellationToken GetRequestAbortedOrNone()
    {
        return LazyServiceProvider.LazyGetService<IHttpContextAccessor>()?.HttpContext?.RequestAborted
               ?? CancellationToken.None;
    }

    protected virtual void EnsureHostSide()
    {
        if (CurrentTenant.Id != null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.HostSideOnly);
        }
    }
}
