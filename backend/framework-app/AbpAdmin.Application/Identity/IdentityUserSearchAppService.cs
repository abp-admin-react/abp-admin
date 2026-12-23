using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using AbpAdmin.Linq.DynamicQueryable;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;
using Volo.Abp.Validation;

namespace AbpAdmin.Identity;

[Authorize(IdentityPermissions.Users.Default)]
public class IdentityUserSearchAppService : AbpAdminAppService, IIdentityUserSearchAppService
{
    private static readonly string[] SortableFields =
    [
        nameof(IdentityUser.UserName),
        nameof(IdentityUser.Email),
        nameof(IdentityUser.Name),
        nameof(IdentityUser.CreationTime),
    ];

    private static readonly List<DynamicComparison> TextComparisons = new()
    {
        DynamicComparison.Equal,
        DynamicComparison.NotEqual,
        DynamicComparison.Contains,
        DynamicComparison.NotContains,
        DynamicComparison.StartsWith,
        DynamicComparison.EndsWith,
        DynamicComparison.Null,
        DynamicComparison.NotNull,
    };

    private static readonly List<DynamicSearchFieldDto> AvailableFields = new()
    {
        new()
        {
            Field = nameof(IdentityUser.UserName), DisplayName = "UserName", ValueType = "string",
            Comparisons = TextComparisons,
        },
        new()
        {
            Field = nameof(IdentityUser.Email), DisplayName = "Email", ValueType = "string",
            Comparisons = TextComparisons,
        },
        new()
        {
            Field = nameof(IdentityUser.Name), DisplayName = "Name", ValueType = "string",
            Comparisons = TextComparisons,
        },
        new()
        {
            Field = nameof(IdentityUser.Surname), DisplayName = "Surname", ValueType = "string",
            Comparisons = TextComparisons,
        },
        new()
        {
            Field = nameof(IdentityUser.PhoneNumber), DisplayName = "PhoneNumber", ValueType = "string",
            Comparisons = TextComparisons,
        },
        new()
        {
            Field = nameof(IdentityUser.IsActive), DisplayName = "IsActive", ValueType = "boolean",
            Comparisons = new List<DynamicComparison> { DynamicComparison.Equal, DynamicComparison.NotEqual },
        },
        new()
        {
            Field = nameof(IdentityUser.EmailConfirmed), DisplayName = "EmailConfirmed", ValueType = "boolean",
            Comparisons = new List<DynamicComparison> { DynamicComparison.Equal, DynamicComparison.NotEqual },
        },
        new()
        {
            Field = nameof(IdentityUser.CreationTime), DisplayName = "CreationTime", ValueType = "date",
            Comparisons = new List<DynamicComparison>
            {
                DynamicComparison.Equal, DynamicComparison.NotEqual,
                DynamicComparison.LessThan, DynamicComparison.LessThanOrEqual,
                DynamicComparison.GreaterThan, DynamicComparison.GreaterThanOrEqual,
            },
        },
    };

    private const int MaxConditions = 32;

    private readonly IPermissionChecker _permissionChecker;
    private readonly IAdminGridProjections _gridProjections;

    public IdentityUserSearchAppService(IPermissionChecker permissionChecker, IAdminGridProjections gridProjections)
    {
        _permissionChecker = permissionChecker;
        _gridProjections = gridProjections;
    }

    public virtual async Task<PagedResultDto<IdentityUserGridRowDto>> QueryAsync(GridQueryInput input)
    {
        var fields = await EmployeeFields.ReadAsync(_permissionChecker);
        var canViewMembers = await _permissionChecker.IsGrantedAsync(AbpAdminPermissions.Members.Default);
        var now = new DateTimeOffset(Clock.Now);
        var ordered = IdentityUserGridQuery.Apply(await _gridProjections.UsersAsync(), input, fields, now);
        var total = await AsyncExecuter.LongCountAsync(ordered);
        var rows = await AsyncExecuter.ToListAsync(
            from r in ordered.Skip(input.SkipCount).Take(input.MaxResultCount)
            let contact = fields.Contact && r.CanViewContact
            let security = fields.Security && r.CanViewSecurity
            select new IdentityUserGridRowDto
            {
                Id = r.User.Id,
                CanViewContact = contact,
                CanViewSecurity = security,
                CanUpdate = r.CanUpdate,
                CanExport = r.CanExport,
                CanDelete = r.CanDelete,
                CanManageAccess = r.CanManageAccess,
                CanManageDepartments = r.CanManageDepartments,
                CanManageRoles = r.CanManageRoles,
                CanManagePermissions = r.CanManagePermissions,
                CanImpersonate = r.CanImpersonate,
                Nickname = r.Nickname,
                Admission = r.Employee == null ? "pending" : r.Employee.IsEnabled ? "enabled" : "revoked",
                EmployeeVersion = r.Employee == null ? null : r.Employee.SessionVersion,
                MemberId = canViewMembers && r.Employee != null ? r.Employee.MemberId : null,
                IsBuiltIn = r.Employee != null && r.Employee.IsBuiltIn,
                UserName = contact ? r.User.UserName : r.SafeLoginName ?? "",
                Name = r.User.Name,
                Surname = r.User.Surname,
                Email = contact ? r.User.Email : StringMasker.Email(r.User.Email),
                EmailConfirmed = security ? r.User.EmailConfirmed : null,
                PhoneNumber = contact ? r.User.PhoneNumber : IdentityUserGridQuery.MaskPhone(r.User.PhoneNumber),
                PhoneNumberConfirmed = security ? r.User.PhoneNumberConfirmed : null,
                IsActive = r.User.IsActive,
                LockoutEnabled = security ? r.User.LockoutEnabled : null,
                LockoutEnd = security ? r.User.LockoutEnd : null,
                IsLocked = security ? r.User.LockoutEnd > now : null,
                TwoFactorEnabled = security ? r.User.TwoFactorEnabled : null,
                AccessFailedCount = security ? r.User.AccessFailedCount : null,
                CreationTime = r.User.CreationTime,
                LastPasswordChangeTime = security ? r.User.LastPasswordChangeTime : null,
                ConcurrencyStamp = r.User.ConcurrencyStamp
            });
        return new PagedResultDto<IdentityUserGridRowDto>(total, rows);
    }

    private static IEnumerable<DynamicSearchFieldDto> VisibleFields(EmployeeFields fields) =>
        AvailableFields.Where(f => f.Field switch
        {
            nameof(IdentityUser.Email) or nameof(IdentityUser.PhoneNumber) => fields.Contact,
            nameof(IdentityUser.EmailConfirmed) => fields.Security,
            _ => true
        });

    public virtual async Task<List<DynamicSearchFieldDto>> GetAvailableFieldsAsync()
    {
        var fields = await EmployeeFields.ReadAsync(_permissionChecker);
        return VisibleFields(fields).Select(f => new DynamicSearchFieldDto
        {
            Field = f.Field,
            DisplayName = f.DisplayName,
            ValueType = f.ValueType,
            Comparisons = new List<DynamicComparison>(f.Comparisons),
        }).ToList();
    }

    public virtual async Task<PagedResultDto<IdentityUserSearchItemDto>> SearchAsync(
        IdentityUserDynamicSearchInput input)
    {
        if (input.Conditions.Count > MaxConditions)
        {
            throw new AbpValidationException(
                L["AbpAdmin:TooManySearchConditions", input.Conditions.Count, MaxConditions]);
        }

        var fields = await EmployeeFields.ReadAsync(_permissionChecker);
        var fieldMap = VisibleFields(fields).ToDictionary(f => f.Field);
        foreach (var condition in input.Conditions)
        {
            if (!fieldMap.TryGetValue(condition.Field, out var fieldMeta))
            {
                throw new UserFriendlyException(L["AbpAdmin:InvalidSearchField", condition.Field]);
            }

            if (!fieldMeta.Comparisons.Contains(condition.Comparison))
            {
                throw new UserFriendlyException(
                    L["AbpAdmin:InvalidSearchComparison", condition.Field, condition.Comparison.ToString()]);
            }
        }

        ValidateSorting(input.Sorting, SortableFields.Where(fieldMap.ContainsKey).ToArray());

        var filtered = (await _gridProjections.UsersAsync()).Select(r => new
        {
            r.User.Id,
            r.User.Name,
            r.User.Surname,
            r.User.IsActive,
            r.User.CreationTime,
            UserName = fields.Contact && r.CanViewContact ? r.User.UserName : r.SafeLoginName,
            Email = fields.Contact && r.CanViewContact ? r.User.Email : null,
            PhoneNumber = fields.Contact && r.CanViewContact ? r.User.PhoneNumber : null,
            EmailConfirmed = fields.Security && r.CanViewSecurity ? r.User.EmailConfirmed : (bool?)null,
            CanViewContact = fields.Contact && r.CanViewContact,
            CanViewSecurity = fields.Security && r.CanViewSecurity,
            RawEmail = r.User.Email,
            RawPhone = r.User.PhoneNumber
        });

        try
        {
            filtered = filtered.DynamicQuery(input.Conditions, fieldMap.Keys, field => field switch
            {
                nameof(IdentityUser.Email) or nameof(IdentityUser.PhoneNumber) => r => r.CanViewContact,
                nameof(IdentityUser.EmailConfirmed) => r => r.CanViewSecurity,
                nameof(IdentityUser.UserName) => r => r.UserName != null,
                _ => null
            });
        }
        catch (Exception ex) when (ex is not UserFriendlyException
            && (ex is FormatException or InvalidOperationException or ArgumentException or OverflowException))
        {
            throw new UserFriendlyException(L["AbpAdmin:InvalidSearchCondition", ex.Message]);
        }

        var totalCount = await AsyncExecuter.CountAsync(filtered);
        var ordered = string.IsNullOrWhiteSpace(input.Sorting)
            ? filtered.OrderByDescending(u => u.CreationTime)
            : filtered.OrderBy(input.Sorting);
        var items = await AsyncExecuter.ToListAsync(
            ordered
                .ThenBy(r => r.Id)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .Select(r => new IdentityUserSearchItemDto
                {
                    Id = r.Id,
                    UserName = r.UserName ?? "",
                    Name = r.Name,
                    Surname = r.Surname,
                    IsActive = r.IsActive,
                    CreationTime = r.CreationTime,
                    EmailConfirmed = r.EmailConfirmed,
                    Email = r.CanViewContact ? r.RawEmail : StringMasker.Email(r.RawEmail),
                    PhoneNumber = r.CanViewContact ? r.RawPhone : IdentityUserGridQuery.MaskPhone(r.RawPhone)
                }));

        return new PagedResultDto<IdentityUserSearchItemDto>(totalCount, items);
    }
}
