using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using AbpAdmin.Ledger.Integration.Contracts;
using AbpAdmin.Ledger.Localization;
using AbpAdmin.Ledger.Permissions;
using AbpAdmin.Ledger.Services.Dtos;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;

namespace AbpAdmin.Ledger.Services;

/// <summary>通用权限检查只区分未登录和无权访问。具体服务还须检查代理或申请人范围，必要时返回 404，避免泄露他人记录。</summary>
public abstract class FinanceAppServiceBase : ApplicationService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    protected FinanceAppServiceBase()
    {
        LocalizationResource = typeof(LedgerResource);
    }

    protected async Task RequireAnyAsync(string? errorCode, params string[] permissions)
    {
        if (!CurrentUser.IsAuthenticated)
        {
            throw new AbpAuthorizationException(code: AbpAuthorizationErrorCodes.GivenPolicyHasNotGranted);
        }

        foreach (var p in permissions)
        {
            if (await AuthorizationService.IsGrantedAsync(p))
            {
                return;
            }
        }

        if (errorCode == null)
        {
            throw new AbpAuthorizationException(code: AbpAuthorizationErrorCodes.GivenPolicyHasNotGranted)
                .WithData("PolicyName", string.Join(" | ", permissions));
        }

        throw new BusinessException(errorCode).WithData("Permission", string.Join(" | ", permissions));
    }

    protected Guid RequireUserId() =>
        CurrentUser.Id ?? throw new AbpAuthorizationException(code: AbpAuthorizationErrorCodes.GivenPolicyHasNotGranted);

    protected async Task<Guid?> ResolveAgentScopeAsync()
    {
        if (await AuthorizationService.IsGrantedAsync(FinancePermissions.Scope.All))
        {
            return null;
        }

        return await AuthorizationService.IsGrantedAsync(FinancePermissions.Scope.Agent)
            ? RequireUserId()
            : null;
    }

    protected static (int Skip, int Take) Paging(FinListInput input) =>
        (Math.Max(0, input.SkipCount),
         input.MaxResultCount <= 0 ? DefaultPageSize : Math.Min(MaxPageSize, input.MaxResultCount));

    protected static List<TEnum>? ParseStatuses<TEnum>(string? raw) where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var result = new List<TEnum>();
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<TEnum>(part, ignoreCase: true, out var v) || !Enum.IsDefined(v))
            {
                throw new BusinessException(FinanceErrorCodes.InvalidEvent).WithData("Field", "status").WithData("Value", part);
            }

            result.Add(v);
        }

        return result;
    }
}
