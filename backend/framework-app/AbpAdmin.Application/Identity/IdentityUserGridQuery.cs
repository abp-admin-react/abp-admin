using System;
using System.Linq;
using AbpAdmin.Grids;

namespace AbpAdmin.Identity;

public static class IdentityUserGridQuery
{
    /// <summary>列表和导出在 EF 的租户、软删除过滤器之上使用同一组业务条件和稳定排序。</summary>
    public static IOrderedQueryable<UserGridRecord> Apply(IQueryable<UserGridRecord> users, GridQueryInput input,
        bool canUpdateUsers, DateTimeOffset now)
    {
        // 同一次查询统一使用一个时刻，以免筛选和显示在锁定到期边界上产生分歧。
        var columns = new GridQueryDefinition<UserGridRecord>()
            .Field("id", r => r.User.Id)
            .SearchableField("nickname", r => r.DisplayName)
            .SearchableField("userName", r => canUpdateUsers ? r.User.UserName : r.SafeLoginName)
            .SearchableField("name", r => r.User.Name)
            .SearchableField("surname", r => r.User.Surname)
            .Field("emailConfirmed", r => r.User.EmailConfirmed)
            .Field("isActive", r => r.User.IsActive)
            .Field("isLocked", r => r.User.LockoutEnd > now)
            .Field("status", r => !r.User.IsActive ? "inactive" : r.User.LockoutEnd > now ? "locked" : "active", "eq", "ne")
            .Field("accessFailedCount", r => r.User.AccessFailedCount)
            .Field("creationTime", r => r.User.CreationTime);
        if (canUpdateUsers)
        {
            // 读取明文及 2FA 状态均需 Users.Update。只读账号的条件和排序也遵循同一权限。
            columns.SearchableField("email", r => r.User.Email)
                .SearchableField("phoneNumber", r => r.User.PhoneNumber)
                .Field("twoFactorEnabled", r => r.User.TwoFactorEnabled);
        }

        return columns.OrderBy(columns.Filter(users, input), input, "nickname", false, r => r.User.Id);
    }
}
