using System.Threading.Tasks;
using AbpAdmin.Permissions;
using Volo.Abp.Authorization.Permissions;

namespace AbpAdmin.Identity;

public readonly record struct EmployeeFields(bool Contact, bool Security)
{
    public static async Task<EmployeeFields> ReadAsync(IPermissionChecker permissions) =>
        new(await permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewContact),
            await permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewSecurity));
}
