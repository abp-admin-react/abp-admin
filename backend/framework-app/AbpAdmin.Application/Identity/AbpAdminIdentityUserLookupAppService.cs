using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace AbpAdmin.Identity;

/// <summary>兼容原生员工查找接口，结果受员工可见范围限制。</summary>
[Obsolete("仅兼容 ABP 的旧用户查找控制器。")]
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IIdentityUserLookupAppService))]
[RemoteService(false)]
[Authorize(IdentityPermissions.UserLookup.Default)]
[Authorize(IdentityPermissions.Users.Default)]
public class AbpAdminIdentityUserLookupAppService(IIdentityUserAppService users)
    : AbpAdminAppService, IIdentityUserLookupAppService
{
    public virtual async Task<UserData?> FindByIdAsync(Guid id) =>
        await users.FindByIdAsync(id) is { } user ? Map(user) : null;

    public virtual async Task<UserData?> FindByUserNameAsync(string userName) =>
        await users.FindByUsernameAsync(userName) is { } user ? Map(user) : null;

    public virtual async Task<ListResultDto<UserData>> SearchAsync(UserLookupSearchInputDto input)
    {
        var page = await users.GetListAsync(new GetIdentityUsersInput
        {
            SkipCount = input.SkipCount, MaxResultCount = input.MaxResultCount,
            Filter = input.Filter, Sorting = input.Sorting
        });
        return new(page.Items.Select(Map).ToList());
    }

    public virtual async Task<long> GetCountAsync(UserLookupCountInputDto input) =>
        (await users.GetListAsync(new GetIdentityUsersInput { Filter = input.Filter, MaxResultCount = 1 })).TotalCount;

    private static UserData Map(IdentityUserDto user) => new(user.Id, user.UserName, user.Email, user.Name, user.Surname,
        user.EmailConfirmed, user.PhoneNumber, user.PhoneNumberConfirmed, user.TenantId, user.IsActive, user.ExtraProperties);
}
