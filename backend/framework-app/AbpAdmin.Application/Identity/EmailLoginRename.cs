using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

internal static class EmailLoginRename
{
    internal static async Task<string?> PrepareAsync(IdentityUserManager users, IOptions<IdentityOptions> options,
        Guid id, string login, string email, string? stamp, bool canChangeEmail = true)
    {
        if (login == null || !UserNickname.IsEmailAddress(login))
            return stamp;
        var user = await users.GetByIdAsync(id);
        if (string.Equals(user.UserName, login, StringComparison.OrdinalIgnoreCase))
            return stamp; // Keep the login name of an existing account, including unrelated legacy email aliases.
        // Validate the requested pair before ABP mutates the tracked login, even for nontransactional callers.
        if (UserNickname.IsMismatchedEmailLogin(login, canChangeEmail ? email : user.Email))
            throw new BusinessException(AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch);
        if (!canChangeEmail || string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
            return stamp;
        // ABP normally sets UserName first. A simultaneous rename to a new email must establish the email first.
        await options.SetAsync();
        user.SetConcurrencyStampIfNotNull(stamp);
        (await users.SetEmailAsync(user, email)).CheckErrors();
        return user.ConcurrencyStamp;
    }
}
