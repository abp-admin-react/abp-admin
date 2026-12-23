using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

/// <summary>员工表单在一个事务内校验并保存身份、准入和部门成员关系。</summary>
[RemoteService(false)]
[Authorize(IdentityPermissions.Users.Default)]
public class EmployeeProfileAppService(
    IIdentityUserAppService users,
    IIdentityUserRepository userRepository,
    IdentityUserManager userManager,
    IRepository<OrganizationUnit, Guid> departmentRepository,
    IIdentityRoleRepository roles,
    IUserDirectRoleNameLookup directRoles,
    EmployeeRegistry registry) : AbpAdminAppService, IEmployeeProfileAppService
{
    [Authorize(AbpAdminPermissions.OrganizationUnits.Default)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    public virtual async Task<List<EmployeeDepartmentDto>> GetDepartmentsAsync(Guid? userId)
    {
        await AuthorizationService.CheckAsync(userId.HasValue
            ? IdentityPermissions.Users.Update : IdentityPermissions.Users.Create);
        if (userId.HasValue)
            await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(
                userId.Value, IdentityPermissions.Users.Update, AbpAdminPermissions.OrganizationUnits.ManageMembers);
        var current = userId.HasValue ? await MembershipsAsync(userId.Value) : [];
        var units = await AsyncExecuter.ToListAsync(await departmentRepository.WithDetailsAsync(unit => unit.Roles));
        var names = await RoleNamesAsync(units);
        return units.OrderBy(unit => unit.Code).Select(unit => new EmployeeDepartmentDto
        {
            Id = unit.Id,
            ParentId = unit.ParentId,
            DisplayName = unit.DisplayName,
            Code = unit.Code,
            IsMember = current.Contains(unit.Id),
            RoleNames = unit.Roles.Where(link => names.ContainsKey(link.RoleId))
                .Select(link => names[link.RoleId]).Order().ToArray()
        }).ToList();
    }

    [Authorize(IdentityPermissions.Users.Create)]
    [UnitOfWork(isTransactional: true)]
    public virtual Task<IdentityUserDto> CreateAsync(CreateUserWithNicknameDto input) =>
        IdentityUserUpdateTransaction.RunAsync(UnitOfWorkManager, async () =>
        {
            var profile = input.ToIdentityInput();
            if (input.OrganizationUnitIds is not { Length: > 0 }) return await users.CreateAsync(profile);

            await AuthorizationService.CheckAsync(AbpAdminPermissions.OrganizationUnits.Default);
            await AuthorizationService.CheckAsync(AbpAdminPermissions.OrganizationUnits.ManageMembers);
            var selected = input.OrganizationUnitIds.ToHashSet();
            profile.RoleNames = await DirectRoleSelectionAsync(null, [], selected, profile.RoleNames);
            var user = await users.CreateAsync(profile);
            foreach (var unitId in selected)
                await userManager.AddToOrganizationUnitAsync(user.Id, unitId);
            return user;
        });

    [Authorize(IdentityPermissions.Users.Update)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.Default)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    [UnitOfWork(isTransactional: true)]
    public virtual Task<IdentityUserDto> UpdateAsync(Guid id, UpdateEmployeeWithDepartmentsDto input) =>
        IdentityUserUpdateTransaction.RunAsync(UnitOfWorkManager, async () =>
        {
            await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(
                id, IdentityPermissions.Users.Update, AbpAdminPermissions.OrganizationUnits.ManageMembers);
            if (await registry.IsBuiltInAsync(id)) throw new BusinessException(ClientErrorCodes.Forbidden);
            var current = await MembershipsAsync(id);
            if (!current.SetEquals(input.ExpectedOrganizationUnitIds) || string.IsNullOrWhiteSpace(input.ConcurrencyStamp))
                throw new AbpDbConcurrencyException("Employee departments changed. Reload before saving.");

            var selected = input.OrganizationUnitIds.ToHashSet();
            input.RoleNames = await DirectRoleSelectionAsync(id, current, selected, input.RoleNames);
            var user = await users.UpdateAsync(id, input);
            foreach (var unitId in current.Except(selected))
                await userManager.RemoveFromOrganizationUnitAsync(id, unitId);
            foreach (var unitId in selected.Except(current))
                await userManager.AddToOrganizationUnitAsync(id, unitId);
            return user;
        });

    private async Task<HashSet<Guid>> MembershipsAsync(Guid id) =>
        (await userRepository.GetOrganizationUnitsAsync(id)).Select(unit => unit.Id).ToHashSet();

    private async Task<Dictionary<Guid, string>> RoleNamesAsync(IEnumerable<OrganizationUnit> units)
    {
        var ids = units.SelectMany(unit => unit.Roles).Select(link => link.RoleId).Distinct().ToList();
        return ids.Count == 0 ? [] : (await roles.GetListAsync(ids)).ToDictionary(role => role.Id, role => role.Name);
    }

    private async Task<string[]?> DirectRoleSelectionAsync(
        Guid? userId, HashSet<Guid> current, HashSet<Guid> selected, string[]? requested)
    {
        if (selected.Count == 0) return requested;

        var query = await departmentRepository.WithDetailsAsync(unit => unit.Roles);
        var units = await AsyncExecuter.ToListAsync(query.Where(unit => selected.Contains(unit.Id)));
        if (units.Count != selected.Count)
            throw new EntityNotFoundException(typeof(OrganizationUnit), selected.Except(units.Select(u => u.Id)).First());
        var names = await RoleNamesAsync(units);
        foreach (var role in units.Where(u => !current.Contains(u.Id)).SelectMany(u => u.Roles))
            OrganizationUnitRoleConferralGuard.EnsureRoleAttachable(names.GetValueOrDefault(role.RoleId), CurrentUser.Roles);

        if (requested is not { Length: > 0 }) return requested;
        var inherited = names.Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (userId.HasValue) inherited.ExceptWith(await directRoles.GetAsync(userId.Value));
        return requested.Where(name => !inherited.Contains(name)).ToArray();
    }
}
