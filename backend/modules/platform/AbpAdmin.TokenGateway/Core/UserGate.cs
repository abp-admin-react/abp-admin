using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.TokenGateway.Core;

public interface ITgUserGate
{
    Task<bool> IsUsableAsync(Guid userId);
}

public class IdentityUserGate(IIdentityUserRepository users, IUnitOfWorkManager uowManager) : ITgUserGate
{
    public async Task<bool> IsUsableAsync(Guid userId)
    {
        if (uowManager.Current != null)
        {
            return await CheckAsync(userId);
        }

        using var uow = uowManager.Begin();
        var usable = await CheckAsync(userId);
        await uow.CompleteAsync();
        return usable;
    }

    private async Task<bool> CheckAsync(Guid userId)
    {
        var user = await users.FindAsync(userId);
        if (user is null || !user.IsActive)
        {
            return false;
        }

        return !(user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow);
    }
}
