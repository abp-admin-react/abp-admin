using System;
using System.Linq;
using System.Security.Claims;
using Volo.Abp.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Identity;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EmployeeProfileTests : AbpAdminApplicationTestBase<AbpAdminEntityFrameworkCoreTestModule>
{
    private readonly IEmployeeProfileAppService _profiles;
    private readonly IIdentityUserAppService _users;
    private readonly IOrganizationUnitAppService _units;

    public EmployeeProfileTests()
    {
        _profiles = GetRequiredService<IEmployeeProfileAppService>();
        _users = GetRequiredService<IIdentityUserAppService>();
        _units = GetRequiredService<IOrganizationUnitAppService>();
    }

    private static CreateUserWithNicknameDto NewEmployee(params Guid[] ids) => new()
    {
        Nickname = "部门员工",
        Email = $"staff-{Guid.NewGuid():N}@example.test",
        Password = "Demo.1q2w3E*",
        OrganizationUnitIds = ids
    };

    private async Task<UpdateEmployeeWithDepartmentsDto> EditAsync(Guid id, Guid[] original, Guid[] selected)
    {
        var user = await _users.GetAsync(id);
        return new UpdateEmployeeWithDepartmentsDto
        {
            UserName = user.UserName!,
            Email = user.Email!,
            ConcurrencyStamp = user.ConcurrencyStamp,
            IsActive = user.IsActive,
            LockoutEnabled = user.LockoutEnabled,
            ExpectedOrganizationUnitIds = original,
            OrganizationUnitIds = selected
        };
    }

    [Fact]
    public async Task Employee_move_keeps_direct_roles_and_drops_inherited_roles()
    {
        using var work = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var principal = GetRequiredService<ICurrentPrincipalAccessor>();
        using var admin = principal.Change(new ClaimsPrincipal(new ClaimsIdentity(
            [..principal.Principal.Claims, new Claim(AbpClaimTypes.Role, "admin")], "Test")));
        var lookup = GetRequiredService<IUserDirectRoleNameLookup>();
        var roles = GetRequiredService<IdentityRoleManager>();
        var direct = new IdentityRole(Guid.NewGuid(), "direct-staff");
        var inherited = new IdentityRole(Guid.NewGuid(), "department-only");
        (await roles.CreateAsync(direct)).Succeeded.ShouldBeTrue();
        (await roles.CreateAsync(inherited)).Succeeded.ShouldBeTrue();
        var first = await _units.CreateAsync(new() { DisplayName = "研发一组" });
        var second = await _units.CreateAsync(new() { DisplayName = "研发二组" });
        await _units.AddRolesAsync(first.Id, [inherited.Id]);

        var form = NewEmployee(first.Id, second.Id, second.Id);
        form.RoleNames = [direct.Name, inherited.Name];
        var user = await _profiles.CreateAsync(form);
        var selected = (await _profiles.GetDepartmentsAsync(user.Id)).Where(x => x.IsMember).ToArray();
        selected.Length.ShouldBe(2);
        selected.Single(x => x.Id == first.Id).RoleNames.ShouldBe([inherited.Name]);
        (await lookup.GetAsync(user.Id)).ShouldBe([direct.Name]);
        (await _users.GetRolesAsync(user.Id)).Items.Select(r => r.Name).ShouldContain(inherited.Name);

        var stale = await EditAsync(user.Id, [first.Id], []);
        await Should.ThrowAsync<AbpDbConcurrencyException>(() => _profiles.UpdateAsync(user.Id, stale));
        var move = await EditAsync(user.Id, [first.Id, second.Id], [second.Id]);
        await _profiles.UpdateAsync(user.Id, move);
        (await _users.GetRolesAsync(user.Id)).Items.Select(r => r.Name).ShouldBe([direct.Name]);
        (await _profiles.GetDepartmentsAsync(user.Id)).Single(x => x.IsMember).Id.ShouldBe(second.Id);

        await _units.AddRolesAsync(first.Id, [direct.Id]);
        var add = await EditAsync(user.Id, [second.Id], [first.Id]);
        add.RoleNames = [direct.Name, inherited.Name];
        await _profiles.UpdateAsync(user.Id, add);
        (await lookup.GetAsync(user.Id)).ShouldBe([direct.Name]);
        var revoke = await EditAsync(user.Id, [first.Id], [first.Id]);
        revoke.RoleNames = [];
        await _profiles.UpdateAsync(user.Id, revoke);
        (await lookup.GetAsync(user.Id)).ShouldBeEmpty();
        (await _users.GetRolesAsync(user.Id)).Items.Select(r => r.Name).ShouldContain(direct.Name);
        await work.RollbackAsync();
    }

    [Fact]
    public async Task Department_cannot_grant_another_operators_role_during_employee_creation()
    {
        var role = new IdentityRole(Guid.NewGuid(), $"other-{Guid.NewGuid():N}");
        var roles = GetRequiredService<IdentityRoleManager>();
        var unit = await _units.CreateAsync(new() { DisplayName = "受限部门" });
        await WithUnitOfWorkAsync(async () =>
        {
            (await roles.CreateAsync(role)).Succeeded.ShouldBeTrue();
            await GetRequiredService<OrganizationUnitManager>().AddRoleToOrganizationUnitAsync(role.Id, unit.Id);
        });
        try
        {
            using var editor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString())], "Test")));
            var input = NewEmployee(unit.Id);
            var error = await Should.ThrowAsync<Volo.Abp.BusinessException>(() => _profiles.CreateAsync(input));
            error.Code.ShouldBe(ClientErrorCodes.Forbidden);
            await WithUnitOfWorkAsync(async () =>
                (await GetRequiredService<IdentityUserManager>().FindByEmailAsync(input.Email)).ShouldBeNull());
        }
        finally
        {
            await _units.DeleteAsync(unit.Id);
            await WithUnitOfWorkAsync(async () => (await roles.DeleteAsync(role)).Succeeded.ShouldBeTrue());
        }
    }

    [Fact]
    public async Task Missing_department_rolls_back_created_identity_and_admission()
    {
        var input = NewEmployee(Guid.NewGuid());
        await Should.ThrowAsync<EntityNotFoundException>(() => _profiles.CreateAsync(input));
        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IdentityUserManager>().FindByEmailAsync(input.Email)).ShouldBeNull());
    }

    [Fact]
    public async Task Failed_department_change_rolls_back_profile_and_previous_membership()
    {
        var department = await _units.CreateAsync(new() { DisplayName = "原部门" });
        var user = await _profiles.CreateAsync(NewEmployee(department.Id));
        try
        {
            var change = await EditAsync(user.Id, [department.Id], [Guid.NewGuid()]);
            change.Name = "不应提交";
            await Should.ThrowAsync<EntityNotFoundException>(() => _profiles.UpdateAsync(user.Id, change));
            (await _users.GetAsync(user.Id)).Name.ShouldBe(user.Name);
            (await _profiles.GetDepartmentsAsync(user.Id)).Single(x => x.IsMember).Id.ShouldBe(department.Id);
        }
        finally
        {
            await _users.DeleteAsync(user.Id);
            await _units.DeleteAsync(department.Id);
        }
    }
}
