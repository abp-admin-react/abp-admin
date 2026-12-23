using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.Identity;
using Volo.Abp.Identity.AspNetCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.Identity;

public class EmployeeSignInManager(
    IdentityUserManager users, IHttpContextAccessor http,
    IUserClaimsPrincipalFactory<IdentityUser> claims, IOptions<IdentityOptions> options,
    ILogger<SignInManager<IdentityUser>> logger, IAuthenticationSchemeProvider schemes,
    IUserConfirmation<IdentityUser> confirmation, IOptions<AbpIdentityOptions> abp,
    ISettingProvider settings, ICurrentTenant tenant, EmployeeRegistry employees)
    : AbpSignInManager(users, http, claims, options, logger, schemes, confirmation, abp, settings, tenant)
{
    public override async Task<bool> CanSignInAsync(IdentityUser user) =>
        await base.CanSignInAsync(user) &&
        await employees.CurrentVersionAsync(user.Id, user.TenantId) != null;
}
