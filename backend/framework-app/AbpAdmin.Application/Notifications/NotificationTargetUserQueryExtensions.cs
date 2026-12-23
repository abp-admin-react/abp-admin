using System;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Identity;

namespace AbpAdmin.Notifications;

public static class NotificationTargetUserQueryExtensions
{
    public static IQueryable<IdentityUser> ApplyBroadcastTarget(
        this IQueryable<IdentityUser> query, string targetType, Guid? targetId)
    {
        return targetType switch
        {
            NotificationBroadcastTargetTypes.All when targetId == null => query,
            NotificationBroadcastTargetTypes.Role when targetId is Guid role && role != Guid.Empty =>
                query.Where(u => u.Roles.Any(r => r.RoleId == role)),
            NotificationBroadcastTargetTypes.OrganizationUnit when targetId is Guid unit && unit != Guid.Empty =>
                query.Where(u => u.OrganizationUnits.Any(o => o.OrganizationUnitId == unit)),
            _ => throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastTarget)
                .WithData("TargetType", targetType)
        };
    }
}
