using System;
using System.Collections.Generic;
using AbpAdmin.ClientErrors;
using Volo.Abp;
using Volo.Abp.Roles;

namespace AbpAdmin.Identity;

public static class OrganizationUnitRoleConferralGuard
{
    internal static bool IsAdminRole(string name) =>
        string.Equals(name, AbpRoleConsts.AdminRoleName, StringComparison.OrdinalIgnoreCase);

    internal static void EnsureNotAdminRole(string name)
    {
        if (IsAdminRole(name))
            throw new BusinessException(ClientErrorCodes.Forbidden);
    }

    public static bool IsPrivilegedOperator(IEnumerable<string> operatorRoleNames)
    {
        foreach (var role in operatorRoleNames)
        {
            if (IsAdminRole(role))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsRoleAttachable(string? targetRoleName, IEnumerable<string> operatorRoleNames)
    {
        if (IsPrivilegedOperator(operatorRoleNames))
        {
            return true;
        }

        var roles = new HashSet<string>(operatorRoleNames, StringComparer.OrdinalIgnoreCase);
        return !string.IsNullOrWhiteSpace(targetRoleName) && roles.Contains(targetRoleName);
    }

    public static void EnsureRoleAttachable(string? targetRoleName, IEnumerable<string> operatorRoleNames)
    {
        if (!IsRoleAttachable(targetRoleName, operatorRoleNames))
        {
            throw new BusinessException(ClientErrorCodes.Forbidden)
                .WithData("RoleName", targetRoleName ?? string.Empty);
        }
    }
}
