using System;
using System.Threading.Tasks;
using AbpAdmin.Localization;
using Microsoft.Extensions.Localization;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Xunit;

namespace AbpAdmin.Identity;

public abstract class IdentityUserAdminAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private static readonly Guid AdminUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    private readonly IIdentityUserAdminAppService _identityUserAdminAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;
    private readonly IStringLocalizer<AbpAdminResource> _localizer;

    protected IdentityUserAdminAppServiceTests()
    {
        _identityUserAdminAppService = GetRequiredService<IIdentityUserAdminAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _localizer = GetRequiredService<IStringLocalizer<AbpAdminResource>>();
    }

    [Fact]
    public async Task GetCurrentAccountStatusAsync_Should_Return_False_For_Normal_User()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "status-test-normal", "status-normal@test.com", "Test@123456");

        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "status-test-normal", "status-normal@test.com"))
        {
            var result = await _identityUserAdminAppService.GetCurrentAccountStatusAsync();

            result.ShouldNotBeNull();
            result.ShouldChangePassword.ShouldBeFalse();
            result.Reason.ShouldBeNull();
        }

        await CleanupTestUserAsync(_userManager, testUserId);
    }

    [Fact]
    public async Task GetCurrentAccountStatusAsync_Should_Return_True_When_Admin_Requires_Change()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "status-test-force", "status-force@test.com", "Test@123456");

        await _identityUserAdminAppService.RequireChangePasswordOnNextLoginAsync(testUserId);

        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "status-test-force", "status-force@test.com"))
        {
            var result = await _identityUserAdminAppService.GetCurrentAccountStatusAsync();

            result.ShouldNotBeNull();
            result.ShouldChangePassword.ShouldBeTrue();
            result.Reason.ShouldNotBeNullOrEmpty();
            result.Reason.ShouldContain(_localizer["AccountStatus:AdminForceChangePassword"].Value);
        }

        await CleanupTestUserAsync(_userManager, testUserId);
    }

    [Fact]
    public async Task GetCurrentAccountStatusAsync_Should_Return_False_For_External_User()
    {
        var user = new IdentityUser(
            Guid.NewGuid(),
            "status-test-external",
            "status-external@test.com")
        {
            IsExternal = true
        };

        var createResult = await _userManager.CreateAsync(user);
        createResult.Succeeded.ShouldBeTrue();

        using (ChangeTestUser(_currentPrincipalAccessor, user.Id, "status-test-external", "status-external@test.com"))
        {
            var result = await _identityUserAdminAppService.GetCurrentAccountStatusAsync();

            result.ShouldNotBeNull();
            result.ShouldChangePassword.ShouldBeFalse();
        }

        await CleanupTestUserAsync(_userManager, user.Id);
    }

    [Fact]
    public async Task RequireChangePasswordOnNextLoginAsync_Should_Set_Flag()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "force-change-test", "force-change@test.com", "Test@123456");

        var userBefore = await _userManager.GetByIdAsync(testUserId);
        userBefore.ShouldChangePasswordOnNextLogin.ShouldBeFalse();

        await _identityUserAdminAppService.RequireChangePasswordOnNextLoginAsync(testUserId);

        var userAfter = await _userManager.GetByIdAsync(testUserId);
        userAfter.ShouldChangePasswordOnNextLogin.ShouldBeTrue();

        await CleanupTestUserAsync(_userManager, testUserId);
    }

    #region 双因素认证测试（管理端按用户 2FA 开关，对标 ABP Identity Pro）

    [Fact]
    public async Task SetTwoFactorEnabledAsync_Should_Throw_Without_Confirmed_Provider()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "2fa-no-provider", "2fa-no-provider@test.com", "Test@123456");

        try
        {
            var exception = await Should.ThrowAsync<BusinessException>(async () =>
                await _identityUserAdminAppService.SetTwoFactorEnabledAsync(
                    testUserId, new SetUserTwoFactorEnabledDto { Enabled = true }));
            exception.Code.ShouldBe("AbpAdmin:TwoFactorRequiresConfirmedProvider");
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, testUserId);
        }
    }

    [Fact]
    public async Task SetTwoFactorEnabledAsync_Should_Enable_After_Email_Confirmed_And_Disable()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "2fa-admin-toggle", "2fa-admin-toggle@test.com", "Test@123456");

        try
        {
            string? stampBefore = null;
            await WithUnitOfWorkAsync(async () =>
            {
                var user = await _userManager.GetByIdAsync(testUserId);
                var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                (await _userManager.ConfirmEmailAsync(user, token)).Succeeded.ShouldBeTrue();
                stampBefore = (await _userManager.GetByIdAsync(testUserId)).SecurityStamp;

                await _identityUserAdminAppService.SetTwoFactorEnabledAsync(
                    testUserId, new SetUserTwoFactorEnabledDto { Enabled = true });

                var afterEnable = await _userManager.GetByIdAsync(testUserId);
                afterEnable.TwoFactorEnabled.ShouldBeTrue();
                afterEnable.SecurityStamp.ShouldNotBe(stampBefore);

                await _identityUserAdminAppService.SetTwoFactorEnabledAsync(
                    testUserId, new SetUserTwoFactorEnabledDto { Enabled = false });

                (await _userManager.GetByIdAsync(testUserId)).TwoFactorEnabled.ShouldBeFalse();
            });

            var persisted = await _userManager.GetByIdAsync(testUserId);
            persisted.TwoFactorEnabled.ShouldBeFalse();
            persisted.SecurityStamp.ShouldNotBe(stampBefore);
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, testUserId);
        }
    }

    [Fact]
    public async Task SetTwoFactorEnabledAsync_Disable_Should_Not_Require_Confirmed_Provider()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "2fa-disable", "2fa-disable@test.com", "Test@123456");

        try
        {
            await _identityUserAdminAppService.SetTwoFactorEnabledAsync(
                testUserId, new SetUserTwoFactorEnabledDto { Enabled = false });

            (await _userManager.GetByIdAsync(testUserId)).TwoFactorEnabled.ShouldBeFalse();
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, testUserId);
        }
    }

    #endregion

    [Fact]
    public async Task Unknown_and_out_of_scope_employees_have_the_same_denial()
    {
        var userName = "limited-" + Guid.NewGuid().ToString("N");
        var id = await CreateIdentityUserAsync(_userManager, userName, $"{userName}@example.test", "Test@123456");
        using var current = ChangeTestUser(_currentPrincipalAccessor, id, userName, $"{userName}@example.test");
        var permissions = GetRequiredService<IPermissionDataSeeder>();
        await WithUnitOfWorkAsync(() => permissions.SeedAsync("U", id.ToString(), [IdentityPermissions.Users.Default]));
        await Should.ThrowAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
            _identityUserAdminAppService.GetDirectRoleNamesAsync(id));
        await WithUnitOfWorkAsync(() => permissions.SeedAsync("U", id.ToString(),
            [IdentityPermissions.Users.Update, IdentityPermissions.Users.ManageRoles, EmployeeDirectoryPermissions.ViewSecurity]));
        (await _identityUserAdminAppService.GetDirectRoleNamesAsync(id)).Items.ShouldBeEmpty();
        await Should.ThrowAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
            _identityUserAdminAppService.GetDirectRoleNamesAsync(Guid.NewGuid()));
        await Should.ThrowAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
            _identityUserAdminAppService.GetDirectRoleNamesAsync(AdminUserId));
        await Should.ThrowAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
            _identityUserAdminAppService.LockAsync(AdminUserId));
    }

    [Fact]
    public async Task GetDirectRoleNamesAsync_Should_Return_Empty_When_User_Has_Only_Ou_Derived_Roles()
    {
        var roleManager = GetRequiredService<IdentityRoleManager>();
        var ouRepository = GetRequiredService<IOrganizationUnitRepository>();
        var ouManager = GetRequiredService<OrganizationUnitManager>();
        var ouRoleName = "ou-only-" + Guid.NewGuid().ToString("N")[..8];
        var testUserId = await CreateIdentityUserAsync(_userManager,
            "ou-only-" + Guid.NewGuid().ToString("N")[..6],
            "ou-only@test.com",
            "Test@123456");

        Guid? ouId = null;
        Guid? ouRoleId = null;
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var ouRole = new IdentityRole(Guid.NewGuid(), ouRoleName);
                (await roleManager.CreateAsync(ouRole)).Succeeded.ShouldBeTrue();
                ouRoleId = ouRole.Id;

                var ou = new OrganizationUnit(Guid.NewGuid(), "ou-only-dept-" + Guid.NewGuid().ToString("N")[..6]);
                await ouManager.CreateAsync(ou);
                ouId = ou.Id;
            });
            await WithUnitOfWorkAsync(async () =>
            {
                await ouManager.AddRoleToOrganizationUnitAsync(ouRoleId!.Value, ouId!.Value);
                var user = await _userManager.GetByIdAsync(testUserId);
                var ou = await ouRepository.GetAsync(ouId.Value);
                await _userManager.AddToOrganizationUnitAsync(user, ou);
            });

            var effective = await WithUnitOfWorkAsync(async () =>
                await _userManager.GetRolesAsync(await _userManager.GetByIdAsync(testUserId)));
            effective.ShouldContain(ouRoleName);

            var direct = await _identityUserAdminAppService.GetDirectRoleNamesAsync(testUserId);
            direct.Items.ShouldBeEmpty();
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, testUserId);
            await CleanupRolesAndUnitAsync(roleManager, ouManager, ouRepository, ouId, ouRoleId);
        }
    }

    [Fact]
    public async Task GetDirectRoleNamesAsync_Should_Exclude_Organization_Unit_Derived_Roles()
    {
        var roleManager = GetRequiredService<IdentityRoleManager>();
        var ouRepository = GetRequiredService<IOrganizationUnitRepository>();
        var ouManager = GetRequiredService<OrganizationUnitManager>();
        var directRoleName = "direct-only-" + Guid.NewGuid().ToString("N")[..8];
        var ouRoleName = "ou-derived-" + Guid.NewGuid().ToString("N")[..8];
        var testUserId = await CreateIdentityUserAsync(_userManager,
            "direct-roles-" + Guid.NewGuid().ToString("N")[..6],
            "direct-roles@test.com",
            "Test@123456");

        Guid? ouId = null;
        Guid? directRoleId = null;
        Guid? ouRoleId = null;
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var directRole = new IdentityRole(Guid.NewGuid(), directRoleName);
                var ouRole = new IdentityRole(Guid.NewGuid(), ouRoleName);
                (await roleManager.CreateAsync(directRole)).Succeeded.ShouldBeTrue();
                (await roleManager.CreateAsync(ouRole)).Succeeded.ShouldBeTrue();
                directRoleId = directRole.Id;
                ouRoleId = ouRole.Id;

                var ou = new OrganizationUnit(Guid.NewGuid(), "direct-roles-ou-" + Guid.NewGuid().ToString("N")[..6]);
                await ouManager.CreateAsync(ou);
                ouId = ou.Id;
            });
            await WithUnitOfWorkAsync(async () =>
            {
                await ouManager.AddRoleToOrganizationUnitAsync(ouRoleId!.Value, ouId!.Value);
                var user = await _userManager.GetByIdAsync(testUserId);
                (await _userManager.AddToRoleAsync(user, directRoleName)).Succeeded.ShouldBeTrue();
                var ou = await ouRepository.GetAsync(ouId.Value);
                await _userManager.AddToOrganizationUnitAsync(user, ou);
            });

            var effective = await WithUnitOfWorkAsync(async () =>
                await _userManager.GetRolesAsync(await _userManager.GetByIdAsync(testUserId)));
            effective.ShouldContain(directRoleName);
            effective.ShouldContain(ouRoleName);

            var direct = await _identityUserAdminAppService.GetDirectRoleNamesAsync(testUserId);
            direct.Items.ShouldBe(new[] { directRoleName }, ignoreOrder: true);
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, testUserId);
            await CleanupRolesAndUnitAsync(roleManager, ouManager, ouRepository, ouId, directRoleId, ouRoleId);
        }
    }

    [Fact]
    public async Task UpdateRoles_Should_Not_Bake_Organization_Unit_Roles_Into_Direct_Membership()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        var lookup = GetRequiredService<IUserDirectRoleNameLookup>();
        var roleManager = GetRequiredService<IdentityRoleManager>();
        var ouRepository = GetRequiredService<IOrganizationUnitRepository>();
        var ouManager = GetRequiredService<OrganizationUnitManager>();
        var directRoleName = "keep-direct-" + Guid.NewGuid().ToString("N")[..8];
        var ouRoleName = "echo-ou-" + Guid.NewGuid().ToString("N")[..8];
        var testUserId = await CreateIdentityUserAsync(_userManager,
            "echo-roles-" + Guid.NewGuid().ToString("N")[..6],
            "echo-roles@test.com",
            "Test@123456");

        Guid? ouId = null;
        Guid? directRoleId = null;
        Guid? ouRoleId = null;
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var directRole = new IdentityRole(Guid.NewGuid(), directRoleName);
                var ouRole = new IdentityRole(Guid.NewGuid(), ouRoleName);
                (await roleManager.CreateAsync(directRole)).Succeeded.ShouldBeTrue();
                (await roleManager.CreateAsync(ouRole)).Succeeded.ShouldBeTrue();
                directRoleId = directRole.Id;
                ouRoleId = ouRole.Id;
                var ou = new OrganizationUnit(Guid.NewGuid(), "echo-ou-" + Guid.NewGuid().ToString("N")[..6]);
                await ouManager.CreateAsync(ou);
                ouId = ou.Id;
            });
            await WithUnitOfWorkAsync(async () =>
            {
                await ouManager.AddRoleToOrganizationUnitAsync(ouRoleId!.Value, ouId!.Value);
                var user = await _userManager.GetByIdAsync(testUserId);
                (await _userManager.AddToRoleAsync(user, directRoleName)).Succeeded.ShouldBeTrue();
                await _userManager.AddToOrganizationUnitAsync(user, await ouRepository.GetAsync(ouId.Value));
            });

            await users.UpdateRolesAsync(testUserId, new IdentityUserUpdateRolesDto
            {
                RoleNames = [directRoleName, ouRoleName],
            });

            var direct = await lookup.GetAsync(testUserId);
            direct.ShouldBe(new[] { directRoleName }, ignoreOrder: true);
            var effective = await WithUnitOfWorkAsync(async () =>
                await _userManager.GetRolesAsync(await _userManager.GetByIdAsync(testUserId)));
            effective.ShouldContain(ouRoleName);
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, testUserId);
            await CleanupRolesAndUnitAsync(roleManager, ouManager, ouRepository, ouId, directRoleId, ouRoleId);
        }
    }

    private async Task CleanupRolesAndUnitAsync(
        IdentityRoleManager roleManager, OrganizationUnitManager ouManager,
        IOrganizationUnitRepository ouRepository, Guid? ouId, params Guid?[] roleIds)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var id in roleIds)
            {
                if (id is not Guid roleId)
                {
                    continue;
                }

                var role = await roleManager.FindByIdAsync(roleId.ToString());
                if (role != null)
                {
                    await roleManager.DeleteAsync(role);
                }
            }
        });
        await WithUnitOfWorkAsync(async () =>
        {
            if (ouId is Guid id)
            {
                var ou = await ouRepository.FindAsync(id);
                if (ou != null)
                {
                    await ouManager.DeleteAsync(ou.Id);
                }
            }
        });
    }
}
