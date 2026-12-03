using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace AbpAdmin.Identity;

// All entry points that use Identity (including public registration) share these checks.
[ExposeServices(typeof(IUserValidator<IdentityUser>))]
public class UserNicknameValidator(IRepository<IdentityUser, Guid> users)
    : IUserValidator<IdentityUser>, ITransientDependency
{
    public async Task<IdentityResult> ValidateAsync(UserManager<IdentityUser> manager, IdentityUser user)
    {
        var errors = new List<IdentityError>();
        if (user.GetProperty(UserNickname.PropertyName) is { } value)
        {
            if (value is string nickname && UserNickname.IsValid(nickname))
                user.SetProperty(UserNickname.PropertyName, nickname.Trim());
            else
                errors.Add(new IdentityError { Code = AbpAdminDomainErrorCodes.Identity.InvalidNickname });
        }

        // ABP 先按登录名查找。新增邮箱形登录名时，只能使用本人的邮箱，让邮箱唯一索引裁决并发。
        // 旧账号可能保留与邮箱不同的登录名；常规改资料、改邮箱时允许保留它。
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
        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray());
    }
}
