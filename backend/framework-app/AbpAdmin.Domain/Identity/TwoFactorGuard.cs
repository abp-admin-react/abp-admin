using Volo.Abp;

namespace AbpAdmin.Identity;

public static class TwoFactorGuard
{
    public static void EnsureCanEnable(Volo.Abp.Identity.IdentityUser user)
    {
        if (!user.EmailConfirmed && !user.PhoneNumberConfirmed)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.TwoFactorRequiresConfirmedProvider);
        }
    }
}
