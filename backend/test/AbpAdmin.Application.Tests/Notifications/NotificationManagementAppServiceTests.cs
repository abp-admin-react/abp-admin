using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EasyAbp.NotificationService.NotificationInfos;
using EasyAbp.NotificationService.Notifications;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Xunit;

namespace AbpAdmin.Notifications;

public abstract class NotificationManagementAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    protected static readonly Guid AdminUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    private readonly INotificationManagementAppService _managementAppService;
    private readonly INotificationRepository _notificationRepository;
    private readonly INotificationInfoRepository _notificationInfoRepository;
    private readonly INotificationDispatcher _dispatcher;
    private readonly IClock _clock;
    private readonly ICurrentTenant _currentTenant;
    private readonly IdentityUserManager _userManager;

    protected NotificationManagementAppServiceTests()
    {
        _managementAppService = GetRequiredService<INotificationManagementAppService>();
        _notificationRepository = GetRequiredService<INotificationRepository>();
        _notificationInfoRepository = GetRequiredService<INotificationInfoRepository>();
        _dispatcher = GetRequiredService<INotificationDispatcher>();
        _clock = GetRequiredService<IClock>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _userManager = GetRequiredService<IdentityUserManager>();
    }

    [Fact]
    public async Task Ambiguous_audience_must_not_expand_to_all_or_allow_repeated_channels()
    {
        var batches = GetRequiredService<IRepository<NotificationBroadcast, Guid>>();
        var before = await batches.GetCountAsync();
        var target = Guid.NewGuid();
        var preview = await Should.ThrowAsync<BusinessException>(() =>
            _managementAppService.PreviewAudienceAsync(new() { TargetType = "All", TargetId = target }));
        preview.Code.ShouldBe(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastTarget);
        var invalid = await Should.ThrowAsync<BusinessException>(() => _managementAppService.BroadcastAsync(new()
        {
            TargetType = "All", TargetId = target, NotificationMethods = ["InApp"], Title = "通知", Body = "正文"
        }));
        invalid.Code.ShouldBe(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastTarget);
        foreach (var channels in new[] { Array.Empty<string>(), ["InApp", "InApp"], ["InApp", "Unknown"] })
        {
            var result = await Should.ThrowAsync<BusinessException>(() => _managementAppService.SendToUsersAsync(new()
            {
                UserIds = [AdminUserId], NotificationMethods = [..channels], Title = "通知", Body = "正文"
            }));
            result.Code.ShouldBe(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastMethods);
        }
        (await batches.GetCountAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task Audience_preview_counts_distinct_current_tenant_accounts_without_broadcasting()
    {
        var batches = GetRequiredService<IRepository<NotificationBroadcast, Guid>>();
        var before = await batches.GetCountAsync();
        var preview = await _managementAppService.PreviewAudienceAsync(new()
        {
            TargetType = "Users",
            UserIds = [AdminUserId, AdminUserId, Guid.NewGuid()]
        });
        preview.TenantId.ShouldBeNull();
        preview.Count.ShouldBe(1);

        foreach (var type in new[] { "Role", "OrganizationUnit" })
        {
            var empty = await _managementAppService.PreviewAudienceAsync(new() { TargetType = type, TargetId = Guid.NewGuid() });
            empty.Count.ShouldBe(0);
            await Should.ThrowAsync<BusinessException>(() =>
                _managementAppService.PreviewAudienceAsync(new() { TargetType = type }));
        }
        await Should.ThrowAsync<BusinessException>(() =>
            _managementAppService.PreviewAudienceAsync(new() { TargetType = "Unexpected" }));
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId, "audience"))
        {
            var tenant = await _managementAppService.PreviewAudienceAsync(new() { TargetType = "All" });
            tenant.TenantId.ShouldBe(tenantId);
            tenant.TenantName.ShouldBe("audience");
            tenant.Count.ShouldBe(0);
        }
        (await batches.GetCountAsync()).ShouldBe(before);
    }

    private async Task<Guid> CreateFailedNotificationAsync()
    {
        var title = "ut-mgmt-" + Guid.NewGuid().ToString("N")[..8];
        await WithUnitOfWorkAsync(async () =>
        {
            await _dispatcher.SendInAppAsync(new SendInAppNotificationInput
            {
                UserIds = new List<Guid> { AdminUserId },
                Title = title,
                Body = "正文"
            });
        });

        return await WithUnitOfWorkAsync(async () =>
        {
            var notification = (await _notificationRepository.GetListAsync(
                    n => n.NotificationMethod == InAppNotificationConsts.NotificationMethod))
                .OrderByDescending(n => n.CreationTime)
                .First();
            notification.SetResult(_clock, false, "ut-failure");
            await _notificationRepository.UpdateAsync(notification);
            return notification.Id;
        });
    }

    [Fact]
    public async Task RetryAsync_Should_Create_Retry_Record_Pointing_To_Original()
    {
        var originalId = await CreateFailedNotificationAsync();

        await WithUnitOfWorkAsync(async () => await _managementAppService.RetryAsync(originalId));

        await WithUnitOfWorkAsync(async () =>
        {
            var retry = (await _notificationRepository.GetListAsync(n => n.RetryForNotificationId == originalId))
                .ShouldHaveSingleItem();
            retry.Success.ShouldBeNull();
            retry.NotificationMethod.ShouldBe(InAppNotificationConsts.NotificationMethod);

            var original = await _notificationRepository.GetAsync(originalId);
            retry.NotificationInfoId.ShouldBe(original.NotificationInfoId);
            retry.UserId.ShouldBe(original.UserId);
        });
    }

    [Fact]
    public async Task Retry_must_recheck_pending_and_successful_attempts_on_the_same_root()
    {
        var rootId = await CreateFailedNotificationAsync();
        await WithUnitOfWorkAsync(() => _managementAppService.RetryAsync(rootId));
        var failure = await Assert.ThrowsAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(() => _managementAppService.RetryAsync(rootId)));
        failure.Code.ShouldBe(AbpAdminDomainErrorCodes.Notifications.OnlyFailedNotificationCanRetry);

        var priorId = await WithUnitOfWorkAsync(async () =>
        {
            var pending = (await _notificationRepository.GetListAsync(n => n.RetryForNotificationId == rootId))
                .ShouldHaveSingleItem();
            pending.SetResult(_clock, false, "retry failed");
            await _notificationRepository.UpdateAsync(pending);
            return pending.Id;
        });
        await WithUnitOfWorkAsync(() => _managementAppService.RetryAsync(priorId));
        await WithUnitOfWorkAsync(async () =>
        {
            var latest = (await _notificationRepository.GetListAsync(n =>
                n.RetryForNotificationId == rootId && n.Id != priorId)).ShouldHaveSingleItem();
            latest.SetResult(_clock, true, null);
            await _notificationRepository.UpdateAsync(latest);
        });

        foreach (var stale in new[] { rootId, priorId })
        {
            var result = await Assert.ThrowsAsync<BusinessException>(() =>
                WithUnitOfWorkAsync(() => _managementAppService.RetryAsync(stale)));
            result.Code.ShouldBe(AbpAdminDomainErrorCodes.Notifications.OnlyFailedNotificationCanRetry);
        }
        var detail = await WithUnitOfWorkAsync(() => _managementAppService.GetAsync(rootId));
        detail.Attempts.Count.ShouldBe(3);
        detail.FinalSuccess.ShouldBe(true);
    }

    [Fact]
    public async Task Concurrent_retry_must_queue_only_one_attempt()
    {
        var rootId = await CreateFailedNotificationAsync();
        async Task<string?> TryQueueAsync()
        {
            try
            {
                await WithUnitOfWorkAsync(() => _managementAppService.RetryAsync(rootId));
                return null;
            }
            catch (BusinessException e) { return e.Code; }
        }

        var attempts = await Task.WhenAll(TryQueueAsync(), TryQueueAsync());
        attempts.Count(code => code == null).ShouldBe(1);
        attempts.Count(code => code == AbpAdminDomainErrorCodes.Notifications.OnlyFailedNotificationCanRetry)
            .ShouldBe(1);
        var detail = await WithUnitOfWorkAsync(() => _managementAppService.GetAsync(rootId));
        detail.Attempts.Count.ShouldBe(2);
    }

    [Fact]
    public async Task RetryAsync_Should_Reject_NonFailed_Notification()
    {
        var title = "ut-pending-" + Guid.NewGuid().ToString("N")[..8];
        await WithUnitOfWorkAsync(async () =>
        {
            await _dispatcher.SendInAppAsync(new SendInAppNotificationInput
            {
                UserIds = new List<Guid> { AdminUserId },
                Title = title,
                Body = "正文"
            });
        });

        var pendingId = await WithUnitOfWorkAsync(async () =>
            (await _notificationRepository.GetListAsync(n => n.NotificationMethod == InAppNotificationConsts.NotificationMethod))
                .OrderByDescending(n => n.CreationTime)
                .First().Id);

        await Assert.ThrowsAsync<BusinessException>(async () =>
            await WithUnitOfWorkAsync(async () => await _managementAppService.RetryAsync(pendingId)));
    }

    [Fact]
    public async Task GetList_Should_Exclude_Retries_By_Default_And_Include_On_Demand()
    {
        var originalId = await CreateFailedNotificationAsync();
        await WithUnitOfWorkAsync(async () => await _managementAppService.RetryAsync(originalId));

        var retryId = await WithUnitOfWorkAsync(async () =>
            (await _notificationRepository.GetListAsync(n => n.RetryForNotificationId == originalId))
                .Single().Id);

        var defaultList = await WithUnitOfWorkAsync(async () =>
            await _managementAppService.GetListAsync(new GetNotificationListInput
            {
                MaxResultCount = 100,
                NotificationMethod = InAppNotificationConsts.NotificationMethod
            }));

        defaultList.Items.ShouldNotContain(x => x.Id == retryId);
        var original = defaultList.Items.FirstOrDefault(x => x.Id == originalId);
        original.ShouldNotBeNull();
        original.RetryCount.ShouldBe(1);
        original.FinalSuccess.ShouldBeNull();

        var gridPage = await WithUnitOfWorkAsync(async () => await _managementAppService.QueryAsync(false, new Grids.GridQueryInput
        {
            Keyword = InAppNotificationConsts.NotificationMethod,
            Filters = [
                new() { Field = "finalSuccess", Conditions = [new() { Op = "eq", Value = "pending" }] },
                new() { Field = "retryCount", Conditions = [new() { Op = "gte", Value = "1" }] }
            ],
            Sort = [new() { Field = "retryCount", Direction = "desc" }],
            MaxResultCount = 100
        }));
        gridPage.Items.ShouldContain(x => x.Id == originalId && x.FinalSuccess == null && x.RetryCount == 1);

        var withRetries = await WithUnitOfWorkAsync(async () =>
            await _managementAppService.GetListAsync(new GetNotificationListInput
            {
                MaxResultCount = 100,
                NotificationMethod = InAppNotificationConsts.NotificationMethod,
                IncludeRetries = true
            }));

        withRetries.Items.ShouldContain(x => x.Id == retryId && x.RetryForNotificationId == originalId);
        withRetries.TotalCount.ShouldBe(defaultList.TotalCount + 1);
    }

    [Fact]
    public async Task GetAsync_Should_Return_Full_Attempt_Chain()
    {
        var originalId = await CreateFailedNotificationAsync();
        await WithUnitOfWorkAsync(async () => await _managementAppService.RetryAsync(originalId));

        var detail = await WithUnitOfWorkAsync(async () => await _managementAppService.GetAsync(originalId));

        detail.Attempts.Count.ShouldBe(2);
        detail.Attempts[0].Id.ShouldBe(originalId);
        detail.Attempts[0].Success.ShouldBe(false);
        detail.Attempts[1].Success.ShouldBeNull();
        detail.NotificationInfoProperties.ShouldNotBeNull();
        detail.NotificationInfoProperties!.ContainsKey(InAppNotificationConsts.TitlePropertyName).ShouldBeTrue();
    }

    [Fact]
    public async Task SendToUsers_Host_Without_TenantId_Should_Reject_Tenant_User()
    {
        var tenantId = Guid.NewGuid();
        Guid tenantUserId;
        using (_currentTenant.Change(tenantId))
        {
            tenantUserId = await WithUnitOfWorkAsync(async () =>
            {
                var user = new IdentityUser(Guid.NewGuid(), "ut.hostsend." + Guid.NewGuid().ToString("N")[..6],
                    $"ut-hs-{Guid.NewGuid():N}@sectest.local", tenantId);
                (await _userManager.CreateAsync(user, "Sectest!1234")).Succeeded.ShouldBeTrue();
                return user.Id;
            });
        }

        var title = "ut-host-bare-" + Guid.NewGuid().ToString("N")[..8];
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(async () =>
                await _managementAppService.SendToUsersAsync(new SendToUsersNotificationInput
                {
                    UserIds = new List<Guid> { tenantUserId },
                    NotificationMethods = new List<string> { InAppNotificationConsts.NotificationMethod },
                    Title = title,
                    Body = "bare host"
                })));
        ex.Code.ShouldBe(AbpAdminDomainErrorCodes.Notifications.EmptyUserIds);
    }

    [Fact]
    public async Task SendToUsers_Host_With_TenantId_Should_Change_And_Deliver()
    {
        var tenantId = Guid.NewGuid();
        Guid tenantUserId;
        using (_currentTenant.Change(tenantId))
        {
            tenantUserId = await WithUnitOfWorkAsync(async () =>
            {
                var user = new IdentityUser(Guid.NewGuid(), "ut.hostok." + Guid.NewGuid().ToString("N")[..6],
                    $"ut-ho-{Guid.NewGuid():N}@sectest.local", tenantId);
                (await _userManager.CreateAsync(user, "Sectest!1234")).Succeeded.ShouldBeTrue();
                return user.Id;
            });
        }

        var title = "ut-host-tid-" + Guid.NewGuid().ToString("N")[..8];
        await WithUnitOfWorkAsync(async () =>
            await _managementAppService.SendToUsersAsync(new SendToUsersNotificationInput
            {
                UserIds = new List<Guid> { tenantUserId },
                NotificationMethods = new List<string> { InAppNotificationConsts.NotificationMethod },
                Title = title,
                Body = "host via TenantId",
                TenantId = tenantId
            }));

        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var info = (await _notificationInfoRepository.GetListAsync())
                    .Where(i => i.GetInAppTitle() == title)
                    .ShouldHaveSingleItem();
                info.TenantId.ShouldBe(tenantId);
            });
        }
    }

    [Fact]
    public async Task SendToUsers_Tenant_Cannot_Switch_To_Other_Tenant()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        using (_currentTenant.Change(tenantA))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                WithUnitOfWorkAsync(async () =>
                    await _managementAppService.SendToUsersAsync(new SendToUsersNotificationInput
                    {
                        UserIds = new List<Guid> { AdminUserId },
                        NotificationMethods = new List<string> { InAppNotificationConsts.NotificationMethod },
                        Title = "x",
                        Body = "x",
                        TenantId = tenantB
                    })));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.Notifications.TenantScopeSwitchDenied);
        }
    }
}
