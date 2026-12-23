using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.Identity;

[ExposeServices(typeof(IUserValidator<IdentityUser>))]
public class UserNicknameValidator(IRepository<IdentityUser, Guid> users, IUnitOfWorkManager units)
    : IUserValidator<IdentityUser>, ITransientDependency
{
    public async Task<IdentityResult> ValidateAsync(UserManager<IdentityUser> manager, IdentityUser user)
    {
        using var work = units.Current == null ? units.Begin(isTransactional: false) : null;
        var errors = new List<IdentityError>();
        if (user.TenantId == null && units.Current?.Items.ContainsKey(EmployeeRegistry.BootstrapKey) != true)
        {
            var before = await users.AsyncExecuter.FirstOrDefaultAsync(
                (await users.GetQueryableAsync()).Where(x => x.Id == user.Id).Select(x => x.UserName));
            if (before != user.UserName && (IsReserved(before) || IsReserved(user.UserName)))
                errors.Add(manager.ErrorDescriber.InvalidUserName(user.UserName));
        }
        if (user.GetProperty(UserNickname.PropertyName) is { } value)
        {
            if (value is string nickname && UserNickname.IsValid(nickname))
                user.SetProperty(UserNickname.PropertyName, nickname.Trim());
            else
                errors.Add(new IdentityError { Code = AbpAdminDomainErrorCodes.Identity.InvalidNickname });
        }

        if (user.Email != null && !string.Equals(user.UserName, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            if (await manager.FindByNameAsync(user.Email) is { } alias && alias.Id != user.Id)
            {
                var original = (await users.GetQueryableAsync()).Where(x => x.Id == user.Id).Select(x => x.NormalizedEmail);
                if (await users.AsyncExecuter.FirstOrDefaultAsync(original) != manager.NormalizeEmail(user.Email))
                    errors.Add(manager.ErrorDescriber.DuplicateEmail(user.Email));
            }
            if (UserNickname.IsMismatchedEmailLogin(user.UserName, user.Email))
            {
                var original = (await users.GetQueryableAsync()).Where(x => x.Id == user.Id).Select(x => x.NormalizedUserName);
                if (await users.AsyncExecuter.FirstOrDefaultAsync(original) != manager.NormalizeName(user.UserName))
                    errors.Add(new IdentityError { Code = AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch });
            }
        }
        if (work != null) await work.CompleteAsync();
        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray());
    }

    private static bool IsReserved(string? login) =>
        string.Equals(login?.Trim(), EmployeeRegistry.PlatformLogin, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(login?.Trim(), "admin", StringComparison.OrdinalIgnoreCase);
}
