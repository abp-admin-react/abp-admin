using System;
using AbpAdmin.ClientErrors;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Users;

namespace AbpAdmin.Identity;

public static class EmployeeSessionGuard
{
    public static bool IsDirectSignIn(ICurrentUser current) =>
        current.Id.HasValue && current.FindClaim(EmployeeRegistry.SourceClaim) == null && current.FindClaim(AbpClaimTypes.ImpersonatorUserId) == null &&
        current.FindClaim(EmployeeRegistry.SwitchedAccountClaim) == null;

    public static Guid RequireDirectSignIn(ICurrentUser current) =>
        IsDirectSignIn(current) ? current.GetId() : throw new BusinessException(ClientErrorCodes.Forbidden);
}
