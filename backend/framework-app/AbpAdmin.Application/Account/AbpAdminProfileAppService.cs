using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Identity.Settings;
using Volo.Abp.Settings;
using Volo.Abp.Users;

namespace AbpAdmin.Account;

[Authorize]
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IProfileAppService), typeof(ProfileAppService))]
[RemoteService(false)]
public class AbpAdminProfileAppService(IdentityUserManager users, IOptions<IdentityOptions> options)
    : ProfileAppService(users, options)
{
    public override async Task<ProfileDto> UpdateAsync(UpdateProfileDto input)
    {
        // ABP initializes omitted account DTO extensions to null; a legacy client must preserve the saved nickname.
        if (!input.ExtraProperties.TryGetValue(UserNickname.PropertyName, out var nickname) || nickname == null)
            input.ExtraProperties.Remove(UserNickname.PropertyName);
        var originalStamp = input.ConcurrencyStamp;
        try
        {
            return await IdentityUserUpdateTransaction.RunAsync(UnitOfWorkManager, async () =>
            {
                if (input.UserName != null && UserNickname.IsEmailAddress(input.UserName)
                    && await SettingProvider.IsTrueAsync(IdentitySettingNames.User.IsUserNameUpdateEnabled))
                {
                    var canChangeEmail = await SettingProvider.IsTrueAsync(IdentitySettingNames.User.IsEmailUpdateEnabled);
                    input.ConcurrencyStamp = await EmailLoginRename.PrepareAsync(UserManager, IdentityOptions, CurrentUser.GetId(),
                        input.UserName, input.Email, originalStamp, canChangeEmail);
                }
                return await base.UpdateAsync(input);
            });
        }
        catch (AbpIdentityResultException ex) when (AbpAdminIdentityUserAppService.GetUserValidationErrorCode(ex.IdentityResult) is { } code)
        {
            throw new BusinessException(code, innerException: ex);
        }
        finally
        {
            input.ConcurrencyStamp = originalStamp;
        }
    }
}
