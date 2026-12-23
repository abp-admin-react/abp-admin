using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Desensitization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Users;
using Volo.Abp.Uow;
using AbpAdmin.Permissions;
using AbpAdmin.ClientErrors;
using IdentityUser = Volo.Abp.Identity.IdentityUser;
using UserFields = AbpAdmin.Permissions.AbpAdminPermissions.Identity.Users;

namespace AbpAdmin.Identity;

/// <summary>
/// ABP 原生员工 API。读取和按 ID 操作沿用员工目录的可见范围，不改变登录使用的身份仓储。
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IIdentityUserAppService), typeof(IdentityUserAppService))]
[Volo.Abp.RemoteService(false)]
public class AbpAdminIdentityUserAppService : IdentityUserAppService
{
    private readonly IUserDirectRoleNameLookup _directRoleNameLookup;
    private EmployeeDirectory Directory => LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>();

    private Task<IQueryable<UserGridRecord>> RowsAsync() =>
        LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UsersAsync();

    public AbpAdminIdentityUserAppService(
        IdentityUserManager userManager,
        IIdentityUserRepository userRepository,
        IIdentityRoleRepository roleRepository,
        IOptions<IdentityOptions> identityOptions,
        IPermissionChecker permissionChecker,
        IUserDirectRoleNameLookup directRoleNameLookup)
        : base(userManager, userRepository, roleRepository, identityOptions, permissionChecker)
    {
        _directRoleNameLookup = directRoleNameLookup;
    }

    [Authorize(IdentityPermissions.Users.Default)]
    public override async Task<IdentityUserDto> GetAsync(Guid id) =>
        await FindByIdAsync(id) ?? throw new AbpAuthorizationException();

    [Authorize(IdentityPermissions.Users.Default)]
    public override async Task<IdentityUserDto?> FindByIdAsync(Guid id) =>
        await FindAsync((await RowsAsync()).Where(r => r.User.Id == id));

    [Authorize(IdentityPermissions.Users.Default)]
    public override async Task<IdentityUserDto?> FindByUsernameAsync(string userName)
    {
        var login = UserManager.NormalizeName(userName);
        return await FindAsync((await RowsAsync()).Where(r =>
            r.User.NormalizedUserName == login && (r.CanViewContact || r.SafeLoginName != null)));
    }

    [Authorize(IdentityPermissions.Users.Default)]
    [Authorize(UserFields.ViewContact)]
    public override async Task<IdentityUserDto?> FindByEmailAsync(string email)
    {
        var address = UserManager.NormalizeEmail(email);
        return await FindAsync((await RowsAsync()).Where(r => r.CanViewContact && r.User.NormalizedEmail == address));
    }

    private async Task<IdentityUserDto?> FindAsync(IQueryable<UserGridRecord> query)
    {
        var item = await AsyncExecuter.FirstOrDefaultAsync(query.Select(r => new { r.User, r.CanViewContact, r.CanViewSecurity }));
        return item == null ? null : ForDisplay(ObjectMapper.Map<IdentityUser, IdentityUserDto>(item.User),
            item.CanViewContact, item.CanViewSecurity);
    }

    private static IdentityUserDto ForDisplay(IdentityUserDto dto, bool contact, bool security)
    {
        if (!contact)
        {
            dto.UserName = UserNickname.SafeLoginName(dto.UserName, dto.PhoneNumber) ?? string.Empty;
            dto.Email = StringMasker.Email(dto.Email);
            dto.PhoneNumber = IdentityUserGridQuery.MaskPhone(dto.PhoneNumber);
        }
        dto.ExtraProperties[nameof(IdentityUserGridRowDto.CanViewSecurity)] = security;
        if (!security)
        {
            dto.EmailConfirmed = dto.PhoneNumberConfirmed = dto.LockoutEnabled = false;
            dto.AccessFailedCount = 0;
            dto.LockoutEnd = null;
            dto.LastPasswordChangeTime = null;
        }
        return dto;
    }

    [Authorize(IdentityPermissions.Users.Default)]
    public override async Task<PagedResultDto<IdentityUserDto>> GetListAsync(GetIdentityUsersInput input)
    {
        var fields = await EmployeeFields.ReadAsync(PermissionChecker);
        var users = await RowsAsync();
        var page = EmployeeListInput.From(input, "creationTime desc", input.Filter);
        var ordered = IdentityUserGridQuery.Apply(users, page, fields, new DateTimeOffset(Clock.Now));
        var count = await AsyncExecuter.LongCountAsync(ordered);
        var rows = await AsyncExecuter.ToListAsync(ordered.Skip(page.SkipCount).Take(page.MaxResultCount)
            .Select(x => new { x.User, x.CanViewContact, x.CanViewSecurity }));
        var result = rows.Select(r => ForDisplay(ObjectMapper.Map<IdentityUser, IdentityUserDto>(r.User),
            r.CanViewContact, r.CanViewSecurity)).ToList();
        return new(count, result);
    }

    [Authorize(IdentityPermissions.Users.Default)]
    public override async Task<ListResultDto<IdentityRoleDto>> GetRolesAsync(Guid id)
    {
        await Directory.EnsureVisibleAsync(id);
        return await base.GetRolesAsync(id);
    }

    [Authorize(IdentityPermissions.Users.Default)]
    [Authorize(IdentityPermissions.Users.Create)]
    [UnitOfWork(isTransactional: true)]
    public override Task<IdentityUserDto> CreateAsync(IdentityUserCreateDto input)
        => WithUserValidationErrorsAsync(() => IdentityUserUpdateTransaction.RunAsync(UnitOfWorkManager, async () =>
        {
            var created = await base.CreateAsync(input);
            if (EmployeeSessionGuard.IsDirectSignIn(CurrentUser) &&
                await PermissionChecker.IsGrantedAsync(IdentityPermissions.Users.Update) &&
                await PermissionChecker.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ManageAccess))
                await LazyServiceProvider.LazyGetRequiredService<EmployeeRegistry>().EnrollAsync(created.Id);
            return await FindByIdAsync(created.Id) ?? ForDisplay(created, false, false);
        }));

    private Task<bool> IsBuiltInAsync(Guid id) =>
        LazyServiceProvider.LazyGetRequiredService<EmployeeRegistry>().IsBuiltInAsync(id);

    [Authorize(IdentityPermissions.Users.Delete)]
    [UnitOfWork(isTransactional: true)]
    public override Task DeleteAsync(Guid id) =>
        IdentityUserUpdateTransaction.RunAsync(UnitOfWorkManager, async () =>
        {
            await Directory.EnsureVisibleAsync(id, IdentityPermissions.Users.Delete);
            await LazyServiceProvider.LazyGetRequiredService<EmployeeRegistry>().RemoveForDeletionAsync(id);
            await base.DeleteAsync(id);
        });

    [Authorize(IdentityPermissions.Users.Update)]
    public override Task<IdentityUserDto> UpdateAsync(Guid id, IdentityUserUpdateDto input)
    {
        if (input.ExtraProperties.TryGetValue(UserNickname.PropertyName, out var nickname) && nickname == null)
            input.ExtraProperties.Remove(UserNickname.PropertyName);
        return WithUserValidationErrorsAsync(() =>
            IdentityUserUpdateTransaction.RunAsync(UnitOfWorkManager, async () =>
            {
                var rights = await AsyncExecuter.FirstOrDefaultAsync((await RowsAsync())
                    .Where(r => r.User.Id == id && r.CanUpdate)
                    .Select(r => new { Contact = r.CanViewContact, Security = r.CanViewSecurity, r.CanManageRoles }));
                if (rights == null) throw new AbpAuthorizationException();
                var user = await UserManager.GetByIdAsync(id);
                var fields = new EmployeeFields(rights.Contact, rights.Security);
                if (!fields.Security && !string.IsNullOrEmpty(input.Password)) throw new AbpAuthorizationException();
                var originalStamp = input.ConcurrencyStamp;
                var submitted = (input.UserName, input.Email, input.PhoneNumber, input.LockoutEnabled, input.RoleNames);
                try
                {
                    if (!fields.Contact)
                    {
                        input.Email = user.Email;
                        input.PhoneNumber = user.PhoneNumber;
                        if (UserNickname.SafeLoginName(user.UserName, user.PhoneNumber) == null ||
                            UserNickname.SafeLoginName(input.UserName, user.PhoneNumber) == null)
                            input.UserName = user.UserName;
                    }
                    if (!fields.Security) input.LockoutEnabled = user.LockoutEnabled;
                    if (!rights.CanManageRoles) input.RoleNames = null;
                    if (await IsBuiltInAsync(id) && (!input.IsActive || input.UserName != user.UserName || CurrentUser.Id != id))
                        throw new BusinessException(ClientErrorCodes.Forbidden);
                    input.ConcurrencyStamp = await EmailLoginRename.PrepareAsync(UserManager, IdentityOptions,
                        id, input.UserName, input.Email, originalStamp);
                    return ForDisplay(await base.UpdateAsync(id, input), fields.Contact, fields.Security);
                }
                finally
                {
                    (input.UserName, input.Email, input.PhoneNumber, input.LockoutEnabled, input.RoleNames) = submitted;
                    input.ConcurrencyStamp = originalStamp;
                }
            }));
    }

    private static async Task<IdentityUserDto> WithUserValidationErrorsAsync(Func<Task<IdentityUserDto>> save)
    {
        try
        {
            return await save();
        }
        catch (AbpIdentityResultException ex) when (GetUserValidationErrorCode(ex.IdentityResult) is { } code)
        {
            throw new BusinessException(code, innerException: ex);
        }
    }

    internal static string? GetUserValidationErrorCode(IdentityResult result)
    {
        var duplicateUserName = false;
        var duplicateEmail = false;
        var invalidNickname = false;
        var loginEmailMismatch = false;
        var invalidEmail = false;
        var invalidUserName = false;
        foreach (var error in result.Errors)
        {
            switch (error.Code)
            {
                case nameof(IdentityErrorDescriber.DuplicateUserName):
                    duplicateUserName = true;
                    break;
                case nameof(IdentityErrorDescriber.DuplicateEmail):
                    duplicateEmail = true;
                    break;
                case nameof(IdentityErrorDescriber.InvalidEmail):
                    invalidEmail = true;
                    break;
                case nameof(IdentityErrorDescriber.InvalidUserName):
                    invalidUserName = true;
                    break;
                case AbpAdminDomainErrorCodes.Identity.InvalidNickname:
                    invalidNickname = true;
                    break;
                case AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch:
                    loginEmailMismatch = true;
                    break;
                default:
                    return null;
            }
        }

        if ((invalidEmail && !duplicateEmail) || (invalidUserName && !loginEmailMismatch && !duplicateUserName))
            return null;
        if (loginEmailMismatch)
        {
            if (invalidNickname)
                return duplicateEmail ? AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndLoginEmailMismatchAndDuplicateEmail
                    : AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndLoginEmailMismatch;
            return duplicateEmail ? AbpAdminDomainErrorCodes.Identity.LoginEmailMismatchAndDuplicateEmail
                : AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch;
        }
        if (invalidNickname)
        {
            if (duplicateUserName)
                return duplicateEmail ? AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndDuplicateLoginAndEmail
                    : AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndDuplicateLogin;
            return duplicateEmail ? AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndDuplicateEmail
                : AbpAdminDomainErrorCodes.Identity.InvalidNickname;
        }
        return (duplicateUserName, duplicateEmail) switch
        {
            (true, true) => AbpAdminDomainErrorCodes.Identity.DuplicateUserNameAndEmail,
            (true, false) => AbpAdminDomainErrorCodes.Identity.DuplicateUserName,
            (false, true) => AbpAdminDomainErrorCodes.Identity.DuplicateEmail,
            _ => null
        };
    }

    /// <summary>修改用户角色还需角色管理权限，仅授予资料更新权限无法修改角色。</summary>
    [Authorize(IdentityPermissions.Users.ManageRoles)]
    public override async Task UpdateRolesAsync(Guid id, IdentityUserUpdateRolesDto input)
    {
        await Directory.EnsureVisibleAsync(id, IdentityPermissions.Users.Update, IdentityPermissions.Users.ManageRoles);
        await base.UpdateRolesAsync(id, input);
    }

    protected override async Task<string[]> FilterRolesByCurrentUserAsync(IdentityUser user, string[] inputRoleNames)
    {
        var direct = (await _directRoleNameLookup.GetAsync(user.Id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var effective = (await UserManager.GetRolesAsync(user))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ouOnly = effective.Except(direct, StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var submitted = (inputRoleNames ?? Array.Empty<string>())
            .Where(name => !ouOnly.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (await IsBuiltInAsync(user.Id) && !submitted.Contains(Volo.Abp.Roles.AbpRoleConsts.AdminRoleName, StringComparer.OrdinalIgnoreCase))
            throw new BusinessException(ClientErrorCodes.Forbidden);
        if (await HasAdminRoleAsync())
        {
            return submitted;
        }

        var operatorUser = await UserManager.GetByIdAsync(CurrentUser.GetId());
        var operatorRoles = (await UserManager.GetRolesAsync(operatorUser))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var keepUnmanageable = direct.Except(operatorRoles, StringComparer.OrdinalIgnoreCase);
        var allowedInput = submitted.Intersect(operatorRoles, StringComparer.OrdinalIgnoreCase);
        return keepUnmanageable
            .Concat(allowedInput)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
