using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;

namespace AbpAdmin;

public abstract class AbpAdminApplicationTestBase<TStartupModule> : AbpAdminTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    protected static IDisposable ChangeTestUser(
        ICurrentPrincipalAccessor accessor, Guid userId, string userName, string email, bool emailVerified = false)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, userId.ToString()),
            new Claim(AbpClaimTypes.UserName, userName),
            new Claim(AbpClaimTypes.Email, email)
        });
        if (emailVerified)
        {
            identity.AddClaim(new Claim(AbpClaimTypes.EmailVerified, "true"));
        }
        return accessor.Change(new ClaimsPrincipal(identity));
    }

    protected static async Task<Guid> CreateIdentityUserAsync(
        IdentityUserManager manager, string userName, string email, string password)
    {
        var user = new IdentityUser(Guid.NewGuid(), userName, email);

        var result = await manager.CreateAsync(user, password);
        result.Succeeded.ShouldBeTrue(
            string.Join("; ", result.Errors.Select(e => e.Description)));

        return user.Id;
    }

    protected async Task CleanupTestUserAsync(IdentityUserManager manager, Guid userId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var user = await manager.FindByIdAsync(userId.ToString());
            if (user != null)
            {
                await manager.DeleteAsync(user);
            }
        });
    }
}
