using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace AbpAdmin.Account;

[Authorize]
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IProfileAppService), typeof(ProfileAppService))]
[RemoteService(false)]
public class AbpAdminProfileAppService(IdentityUserManager users, IOptions<IdentityOptions> options)
    : ProfileAppService(users, options)
{
    public override Task<ProfileDto> UpdateAsync(UpdateProfileDto input)
        => PairedEmailLoginUpdate.RunAsync(UnitOfWorkManager, input.UserName, input.Email, () => base.UpdateAsync(input));
}
