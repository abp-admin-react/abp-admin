using System;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using Shouldly;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;
using Xunit;

namespace AbpAdmin.Identity;

public abstract class IdentitySessionAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private static readonly Guid AdminUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    [Fact]
    public async Task Should_List_Session_After_Create()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var appService = GetRequiredService<IIdentitySessionAppService>();

        await WithUnitOfWorkAsync(async () =>
        {
            await manager.CreateAsync(
                AdminUserId,
                Guid.NewGuid().ToString("N"),
                "Web",
                "test-agent",
                "AbpAdmin_App",
                "127.0.0.1");
        });

        var list = await appService.GetListAsync(new GetIdentitySessionListInput
        {
            UserId = AdminUserId,
            MaxResultCount = 20
        });

        list.TotalCount.ShouldBeGreaterThan(0);
        list.Items.ShouldContain(x => x.UserId == AdminUserId);
        list.Items.ShouldContain(x => x.UserId == AdminUserId && x.IpRegion == "内网IP");
    }

    [Fact]
    public async Task Should_Revoke_Session()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var appService = GetRequiredService<IIdentitySessionAppService>();
        var sessionId = Guid.NewGuid().ToString("N");

        var session = await WithUnitOfWorkAsync(() =>
            manager.CreateAsync(AdminUserId, sessionId, "Web", null, "AbpAdmin_App", "127.0.0.1"));

        await appService.RevokeAsync(session.Id);

        (await manager.FindBySessionIdAsync(sessionId)).ShouldBeNull();
    }

    [Fact]
    public async Task Manager_Find_Should_Work_Without_Ambient_UnitOfWork()
    {
        var manager = GetRequiredService<IdentitySessionManager>();

        var session = await manager.FindBySessionIdAsync("no-ambient-uow-probe");
        session.ShouldBeNull();
    }

    [Fact]
    public async Task RevokeAllByUserAsync_Should_Revoke_Only_That_Users_Sessions()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var appService = GetRequiredService<IIdentitySessionAppService>();
        var otherUserId = Guid.NewGuid();

        var adminSessions = new[]
        {
            await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1")),
            await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Api", null, "AbpAdmin_App", "127.0.0.1"))
        };
        var otherSession = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            otherUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));

        try
        {
            await appService.RevokeAllByUserAsync(AdminUserId);

            foreach (var session in adminSessions)
            {
                (await manager.FindBySessionIdAsync(session.SessionId)).ShouldBeNull();
            }
            (await manager.FindBySessionIdAsync(otherSession.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(otherUserId));
        }
    }

    [Fact]
    public async Task RevokeAllByUserAsync_Should_Be_Idempotent_For_Unknown_User()
    {
        var appService = GetRequiredService<IIdentitySessionAppService>();
        await appService.RevokeAllByUserAsync(Guid.NewGuid());
    }

    #region 防并发登录（对标 ABP Identity Pro Prevent Concurrent Login）

    [Fact]
    public async Task CreateAsync_Should_Keep_All_Sessions_By_Default()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var settingManager = GetRequiredService<ISettingManager>();
        await settingManager.SetGlobalAsync(AbpAdminSettings.Account.PreventConcurrentLoginMode, "Disabled");

        var first = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));
        var second = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));

        try
        {
            (await manager.FindBySessionIdAsync(first.SessionId)).ShouldNotBeNull();
            (await manager.FindBySessionIdAsync(second.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(AdminUserId));
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Treat_Invalid_Setting_Value_As_Disabled()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var settingManager = GetRequiredService<ISettingManager>();
        await settingManager.SetGlobalAsync(AbpAdminSettings.Account.PreventConcurrentLoginMode, "Bogus");

        var first = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));
        var second = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));

        try
        {
            (await manager.FindBySessionIdAsync(first.SessionId)).ShouldNotBeNull();
            (await manager.FindBySessionIdAsync(second.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await settingManager.SetGlobalAsync(
                AbpAdminSettings.Account.PreventConcurrentLoginMode, "Disabled");
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(AdminUserId));
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Logout_All_Devices_When_Configured()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var settingManager = GetRequiredService<ISettingManager>();
        await settingManager.SetGlobalAsync(
            AbpAdminSettings.Account.PreventConcurrentLoginMode, "LogoutFromAllDevices");

        try
        {
            var first = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));
            var second = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Api", null, "AbpAdmin_App", "127.0.0.1"));

            (await manager.FindBySessionIdAsync(first.SessionId)).ShouldBeNull();
            (await manager.FindBySessionIdAsync(second.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await settingManager.SetGlobalAsync(
                AbpAdminSettings.Account.PreventConcurrentLoginMode, "Disabled");
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(AdminUserId));
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Logout_Only_Same_Device_Type_When_Configured()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var settingManager = GetRequiredService<ISettingManager>();
        await settingManager.SetGlobalAsync(
            AbpAdminSettings.Account.PreventConcurrentLoginMode, "LogoutFromSameTypeDevices");

        try
        {
            var webFirst = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));
            var apiSession = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Api", null, "AbpAdmin_App", "127.0.0.1"));
            var webSecond = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));

            (await manager.FindBySessionIdAsync(webFirst.SessionId)).ShouldBeNull();
            (await manager.FindBySessionIdAsync(apiSession.SessionId)).ShouldNotBeNull();
            (await manager.FindBySessionIdAsync(webSecond.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await settingManager.SetGlobalAsync(
                AbpAdminSettings.Account.PreventConcurrentLoginMode, "Disabled");
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(AdminUserId));
        }
    }

    #endregion

    #region 刷新类授权的续期语义（被踢会话不得复活——六透镜审查 H1 的回归锚）

    [Fact]
    public async Task RenewAsync_Should_Touch_Existing_Session()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var session = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));

        try
        {
            session.LastAccessed.ShouldBeNull();
            var renewed = await WithUnitOfWorkAsync(() => manager.RenewAsync(
                AdminUserId, session.SessionId, "10.0.0.9"));

            renewed.ShouldNotBeNull();
            renewed.Id.ShouldBe(session.Id);
            renewed.LastAccessed.ShouldNotBeNull();
            renewed.IpAddresses.ShouldContain("10.0.0.9");
            (await manager.FindBySessionIdAsync(session.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(AdminUserId));
        }
    }

    [Fact]
    public async Task RenewAsync_Should_Not_Revive_Revoked_Session()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var session = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));
        await WithUnitOfWorkAsync(() => manager.RevokeAsync(session.Id));

        var renewed = await WithUnitOfWorkAsync(() => manager.RenewAsync(
            AdminUserId, session.SessionId, "127.0.0.1"));

        renewed.ShouldBeNull();
        (await manager.FindBySessionIdAsync(session.SessionId)).ShouldBeNull();
    }

    [Fact]
    public async Task RenewAsync_Should_Not_Renew_Another_Users_Session()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var otherUserId = Guid.NewGuid();
        var session = await WithUnitOfWorkAsync(() => manager.CreateAsync(
            otherUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));

        try
        {
            var renewed = await WithUnitOfWorkAsync(() => manager.RenewAsync(
                AdminUserId, session.SessionId, "127.0.0.1"));

            renewed.ShouldBeNull();
            (await manager.FindBySessionIdAsync(session.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(otherUserId));
        }
    }

    #endregion

    #region 设备类型解析（三档互踢的区分轴：客户端 device 参数 → Web/Mobile）

    [Theory]
    [InlineData(null, "Web")]
    [InlineData("", "Web")]
    [InlineData("   ", "Web")]
    [InlineData("Web", "Web")]
    [InlineData("Mobile", "Mobile")]
    [InlineData("mobile", "Mobile")]
    [InlineData(" Mobile ", "Mobile")]
    [InlineData("Bogus", "Web")]
    public void DeviceResolver_Should_Fall_Back_To_Web_For_Unknown_Values(
        string? deviceParameter, string expected)
    {
        IdentitySessionDeviceResolver.Resolve(deviceParameter).ShouldBe(expected);
    }

    [Fact]
    public async Task SameType_Mode_Should_Distinguish_Mobile_From_Web()
    {
        var manager = GetRequiredService<IdentitySessionManager>();
        var settingManager = GetRequiredService<ISettingManager>();
        await settingManager.SetGlobalAsync(
            AbpAdminSettings.Account.PreventConcurrentLoginMode, "LogoutFromSameTypeDevices");

        try
        {
            var web = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));
            var mobile = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"),
                IdentitySessionDeviceResolver.Resolve("Mobile"),
                null, "AbpAdmin_App", "127.0.0.1"));
            var webSecond = await WithUnitOfWorkAsync(() => manager.CreateAsync(
                AdminUserId, Guid.NewGuid().ToString("N"), "Web", null, "AbpAdmin_App", "127.0.0.1"));

            (await manager.FindBySessionIdAsync(web.SessionId)).ShouldBeNull("同类型 Web 互踢");
            (await manager.FindBySessionIdAsync(mobile.SessionId)).ShouldNotBeNull("Mobile 是独立设备类型，不被 Web 登录踢掉");
            (await manager.FindBySessionIdAsync(webSecond.SessionId)).ShouldNotBeNull();
        }
        finally
        {
            await settingManager.SetGlobalAsync(
                AbpAdminSettings.Account.PreventConcurrentLoginMode, "Disabled");
            await WithUnitOfWorkAsync(() => manager.RevokeAllForUserAsync(AdminUserId));
        }
    }

    #endregion
}
