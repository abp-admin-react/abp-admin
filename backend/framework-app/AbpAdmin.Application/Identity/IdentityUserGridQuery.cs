using System;
using System.Linq;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;

namespace AbpAdmin.Identity;

public static class IdentityUserGridQuery
{
    private static readonly MaskedAttribute Mobile = new(MaskKindEnum.Mobile);
    internal static string? MaskPhone(string? value) => StringMasker.Mask(value, Mobile);

    public static IOrderedQueryable<UserGridRecord> Apply(IQueryable<UserGridRecord> users, GridQueryInput input,
        EmployeeFields fields, DateTimeOffset now)
    {
        var columns = new GridQueryDefinition<UserGridRecord>()
            .Field("id", r => r.User.Id)
            .SearchableField("nickname", r => r.DisplayName)
            .SearchableField("userName", r => fields.Contact && r.CanViewContact ? r.User.UserName : r.SafeLoginName)
            .SearchableField("name", r => r.User.Name)
            .SearchableField("surname", r => r.User.Surname)
            .Field("isActive", r => r.User.IsActive)
            .Field("lastModificationTime", r => r.User.LastModificationTime)
            .Field("admission", r => r.Employee == null ? "pending" : r.Employee.IsEnabled ? "enabled" : "revoked", "eq", "ne")
            .Field("status", r => !r.User.IsActive ? "inactive" : fields.Security && r.CanViewSecurity && r.User.LockoutEnd > now ? "locked" : "active", "eq", "ne")
            .Field("creationTime", r => r.User.CreationTime);
        if (fields.Contact)
        {
            columns.SearchableField("email", r => r.CanViewContact ? r.User.Email : null)
                .SearchableField("phoneNumber", r => r.CanViewContact ? r.User.PhoneNumber : null);
        }
        if (fields.Security)
        {
            columns.Field("emailConfirmed", r => r.CanViewSecurity ? r.User.EmailConfirmed : (bool?)null)
                .Field("phoneNumberConfirmed", r => r.CanViewSecurity ? r.User.PhoneNumberConfirmed : (bool?)null)
                .Field("lockoutEnabled", r => r.CanViewSecurity ? r.User.LockoutEnabled : (bool?)null)
                .Field("lockoutEnd", r => r.CanViewSecurity ? r.User.LockoutEnd : null)
                .Field("lastPasswordChangeTime", r => r.CanViewSecurity ? r.User.LastPasswordChangeTime : null)
                .Field("isLocked", r => r.CanViewSecurity ? r.User.LockoutEnd > now : (bool?)null)
                .Field("accessFailedCount", r => r.CanViewSecurity ? r.User.AccessFailedCount : (int?)null)
                .Field("twoFactorEnabled", r => r.CanViewSecurity ? r.User.TwoFactorEnabled : (bool?)null);
        }

        return columns.OrderBy(columns.Filter(users, input), input, "nickname", false, r => r.User.Id);
    }
}
