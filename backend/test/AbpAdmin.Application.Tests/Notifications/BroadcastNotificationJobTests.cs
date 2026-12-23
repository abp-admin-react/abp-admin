using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using EasyAbp.NotificationService.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.Notifications;

public abstract class BroadcastNotificationJobTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    protected static readonly Guid AdminUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    private readonly INotificationDispatcher _dispatcher;
    private readonly IRepository<NotificationBroadcast, Guid> _broadcastRepository;
    private readonly INotificationRepository _notificationRepository;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly IdentityUserManager _userManager;

    protected BroadcastNotificationJobTests()
    {
        _dispatcher = GetRequiredService<INotificationDispatcher>();
        _broadcastRepository = GetRequiredService<IRepository<NotificationBroadcast, Guid>>();
        _notificationRepository = GetRequiredService<INotificationRepository>();
        _userRepository = GetRequiredService<IRepository<IdentityUser, Guid>>();
        _userManager = GetRequiredService<IdentityUserManager>();
    }

    private async Task<IdentityUser> CreateUserAsync(string prefix)
    {
        var name = prefix + Guid.NewGuid().ToString("N")[..6];
        var user = new IdentityUser(Guid.NewGuid(), name, name + "@abp.io");
        (await _userManager.CreateAsync(user, "Test@123456")).Succeeded.ShouldBeTrue();
        return user;
    }

    private async Task RunJobOnceAsync(Guid broadcastId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var job = GetRequiredService<BroadcastNotificationJob>();
            await job.ExecuteAsync(new BroadcastNotificationJobArgs(null, broadcastId));
        });
    }

    private async Task<NotificationBroadcast> RunUntilCompleteAsync(Guid broadcastId, int maxRounds = 10)
    {
        for (var i = 0; i < maxRounds; i++)
        {
            await RunJobOnceAsync(broadcastId);
            var state = await WithUnitOfWorkAsync(async () =>
                (await _broadcastRepository.GetAsync(broadcastId)).State);
            if (state is NotificationBroadcastStates.Completed or NotificationBroadcastStates.Failed)
            {
                break;
            }
        }

        return await WithUnitOfWorkAsync(async () => await _broadcastRepository.GetAsync(broadcastId));
    }

    [Fact]
    public async Task Broadcast_To_All_Should_Create_Notifications_For_Every_User()
    {
        await CreateUserAsync("t35-b1-");
        await CreateUserAsync("t35-b2-");
        var marker = "ut-bc-" + Guid.NewGuid().ToString("N")[..8];

        var broadcastId = await WithUnitOfWorkAsync(async () =>
            await _dispatcher.BroadcastAsync(new BroadcastNotificationInput
            {
                TargetType = NotificationBroadcastTargetTypes.All,
                NotificationMethods = new List<string> { InAppNotificationConsts.NotificationMethod },
                Title = marker,
                Body = "广播正文"
            }));

        var broadcast = await RunUntilCompleteAsync(broadcastId);

        broadcast.State.ShouldBe(NotificationBroadcastStates.Completed);
        broadcast.TotalCount.ShouldBeGreaterThanOrEqualTo(2);
        broadcast.SentCount.ShouldBe(broadcast.TotalCount);

        await WithUnitOfWorkAsync(async () =>
        {
            var allUserIds = (await _userRepository.GetListAsync()).Select(u => u.Id).ToList();
            var infoIds = await GetNotificationInfoIdsByTitleAsync(marker);
            var sentUserIds = (await _notificationRepository.GetListAsync(
                    n => infoIds.Contains(n.NotificationInfoId)))
                .Select(n => n.UserId).Distinct().OrderBy(x => x).ToList();
            sentUserIds.ShouldBe(allUserIds.OrderBy(x => x));
        });
    }

    [Fact]
    public async Task Resumed_Job_Should_Skip_Already_Processed_Users()
    {
        await CreateUserAsync("t35-b3-");
        var marker = "ut-rs-" + Guid.NewGuid().ToString("N")[..8];

        var broadcastId = await WithUnitOfWorkAsync(async () =>
            await _dispatcher.BroadcastAsync(new BroadcastNotificationInput
            {
                TargetType = NotificationBroadcastTargetTypes.All,
                NotificationMethods = new List<string> { InAppNotificationConsts.NotificationMethod },
                Title = marker,
                Body = "广播正文"
            }));

        var allUserIds = (await WithUnitOfWorkAsync(async () =>
                (await _userRepository.GetListAsync()).Select(u => u.Id).ToList()))
            .OrderBy(id => id.ToString("D"), StringComparer.OrdinalIgnoreCase)
            .ToList();
        allUserIds.Count.ShouldBeGreaterThanOrEqualTo(2);
        var cursorUserId = allUserIds[0];
        var expectedUserIds = allUserIds.Skip(1).ToList();
        expectedUserIds.ShouldNotBeEmpty();

        await WithUnitOfWorkAsync(async () =>
        {
            var broadcast = await _broadcastRepository.GetAsync(broadcastId);
            broadcast.Start();
            broadcast.Advance(cursorUserId, 1);
            await _broadcastRepository.UpdateAsync(broadcast);
        });

        var broadcast = await RunUntilCompleteAsync(broadcastId);
        broadcast.State.ShouldBe(NotificationBroadcastStates.Completed);

        await WithUnitOfWorkAsync(async () =>
        {
            var allInfos = await GetNotificationInfoIdsByTitleAsync(marker);
            var notificationsOfThisBroadcast = await _notificationRepository.GetListAsync(
                n => allInfos.Contains(n.NotificationInfoId));
            notificationsOfThisBroadcast.ShouldNotBeEmpty();
            notificationsOfThisBroadcast.Select(n => n.UserId).Distinct().OrderBy(x => x)
                .ShouldBe(expectedUserIds.OrderBy(x => x));
        });
    }

    [Theory]
    [InlineData("Unsupported", "InApp")]
    [InlineData("Role", "InApp")]
    [InlineData("All", "InApp,WeirdChannel")]
    [InlineData("All", "InApp,InApp")]
    public async Task Invalid_stored_audience_or_channel_must_fail_before_any_delivery(string target, string methods)
    {
        await CreateUserAsync("delivery-guard-");
        var batch = new NotificationBroadcast(Guid.NewGuid(), null, target, null, methods,
            $"invalid-batch-{Guid.NewGuid():N}", "正文", null, null, 1);
        await WithUnitOfWorkAsync(() => _broadcastRepository.InsertAsync(batch, true));
        await RunJobOnceAsync(batch.Id);

        var saved = await _broadcastRepository.GetAsync(batch.Id);
        saved.State.ShouldBe(NotificationBroadcastStates.Failed);
        saved.SentCount.ShouldBe(0);
        saved.LastProcessedUserId.ShouldBeNull();
        await WithUnitOfWorkAsync(async () => (await GetNotificationInfoIdsByTitleAsync(batch.Title)).ShouldBeEmpty());
    }

    [Fact]
    public async Task Deterministic_Channel_Error_Should_Fail_Broadcast_With_Terminal_State()
    {
        await CreateUserAsync("t35-det-");
        Guid broadcastId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var broadcast = new NotificationBroadcast(
                Guid.NewGuid(),
                null,
                NotificationBroadcastTargetTypes.All,
                null,
                "WeirdChannel",
                "标题",
                "正文",
                null,
                null,
                1);
            await _broadcastRepository.InsertAsync(broadcast, true);
            broadcastId = broadcast.Id;
        });

        await RunJobOnceAsync(broadcastId);

        var broadcastEntity = await WithUnitOfWorkAsync(async () => await _broadcastRepository.GetAsync(broadcastId));
        broadcastEntity.State.ShouldBe(NotificationBroadcastStates.Failed);
        broadcastEntity.CompletionTime.ShouldNotBeNull();
    }

    [Fact]
    public async Task Watchdog_Should_Reenqueue_Stuck_Running_Broadcast_Only()
    {
        var clock = GetRequiredService<Volo.Abp.Timing.IClock>();
        var stuckId = Guid.Empty;
        var freshId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var stuck = new NotificationBroadcast(
                Guid.NewGuid(), null, NotificationBroadcastTargetTypes.All, null,
                InAppNotificationConsts.NotificationMethod, "断链标题", "正文", null, null, 1);
            stuck.Start();
            stuck.LastModificationTime = clock.Now.AddHours(-2);
            await _broadcastRepository.InsertAsync(stuck, true);
            stuckId = stuck.Id;

            var fresh = new NotificationBroadcast(
                Guid.NewGuid(), null, NotificationBroadcastTargetTypes.All, null,
                InAppNotificationConsts.NotificationMethod, "在跑标题", "正文", null, null, 1);
            fresh.Start();
            fresh.LastModificationTime = clock.Now;
            await _broadcastRepository.InsertAsync(fresh, true);
            freshId = fresh.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var watchdog = ServiceProvider
                .GetServices<IScheduledJobHandler>()
                .Single(h => h.JobType == BroadcastNotificationWatchdogJobHandler.JobTypeName);
            await watchdog.ExecuteAsync(new ScheduledJobContext
            {
                JobType = BroadcastNotificationWatchdogJobHandler.JobTypeName
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var jobRepository = GetRequiredService<Volo.Abp.BackgroundJobs.IBackgroundJobRepository>();
            var broadcastJobs = (await jobRepository.GetListAsync())
                .Where(j => j.JobName.Contains(nameof(BroadcastNotificationJobArgs)))
                .ToList();

            broadcastJobs.Any(j => j.JobArgs.Contains(stuckId.ToString())).ShouldBeTrue();
            broadcastJobs.Any(j => j.JobArgs.Contains(freshId.ToString())).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Watchdog_Requeue_Guard_Window_Should_Skip_Recent_Marker_In_Both_Shapes()
    {
        var clock = GetRequiredService<Volo.Abp.Timing.IClock>();
        var expiredBoxedId = Guid.Empty;
        var expiredStringId = Guid.Empty;
        var withinWindowId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            NotificationBroadcast CreateStuck(string title)
            {
                var broadcast = new NotificationBroadcast(
                    Guid.NewGuid(), null, NotificationBroadcastTargetTypes.All, null,
                    InAppNotificationConsts.NotificationMethod, title, "正文", null, null, 1);
                broadcast.Start();
                broadcast.LastModificationTime = clock.Now.AddHours(-2);
                return broadcast;
            }

            var expiredBoxed = CreateStuck("超窗-装箱形态");
            expiredBoxed.ExtraProperties[BroadcastNotificationWatchdogJobHandler.WatchdogRequeuedAtPropertyName] =
                DateTime.UtcNow.AddMinutes(-31);
            await _broadcastRepository.InsertAsync(expiredBoxed, true);
            expiredBoxedId = expiredBoxed.Id;

            var expiredString = CreateStuck("超窗-字符串形态");
            expiredString.ExtraProperties[BroadcastNotificationWatchdogJobHandler.WatchdogRequeuedAtPropertyName] =
                DateTime.UtcNow.AddMinutes(-31).ToString("O");
            await _broadcastRepository.InsertAsync(expiredString, true);
            expiredStringId = expiredString.Id;

            var withinWindow = CreateStuck("窗内-装箱形态");
            withinWindow.ExtraProperties[BroadcastNotificationWatchdogJobHandler.WatchdogRequeuedAtPropertyName] =
                DateTime.UtcNow.AddMinutes(-10);
            await _broadcastRepository.InsertAsync(withinWindow, true);
            withinWindowId = withinWindow.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var watchdog = ServiceProvider
                .GetServices<IScheduledJobHandler>()
                .Single(h => h.JobType == BroadcastNotificationWatchdogJobHandler.JobTypeName);
            await watchdog.ExecuteAsync(new ScheduledJobContext
            {
                JobType = BroadcastNotificationWatchdogJobHandler.JobTypeName
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var jobRepository = GetRequiredService<Volo.Abp.BackgroundJobs.IBackgroundJobRepository>();
            var broadcastJobs = (await jobRepository.GetListAsync())
                .Where(j => j.JobName.Contains(nameof(BroadcastNotificationJobArgs)))
                .ToList();

            broadcastJobs.Any(j => j.JobArgs.Contains(expiredBoxedId.ToString())).ShouldBeTrue(
                "31 分钟前的标记（装箱 DateTime 形态）已超 30 分钟窗口，应重入队");
            broadcastJobs.Any(j => j.JobArgs.Contains(expiredStringId.ToString())).ShouldBeTrue(
                "31 分钟前的标记（UTC \"O\" 字符串形态）已超窗口，应重入队");
            broadcastJobs.Any(j => j.JobArgs.Contains(withinWindowId.ToString())).ShouldBeFalse(
                "10 分钟前的标记仍在防重入窗口内，必须跳过");

            var skipped = await _broadcastRepository.GetAsync(withinWindowId);
            skipped.ExtraProperties.ContainsKey(
                BroadcastNotificationWatchdogJobHandler.WatchdogRequeuedAtPropertyName).ShouldBeTrue();
        });
    }

    private async Task<List<Guid>> GetNotificationInfoIdsByTitleAsync(string title)
    {
        var infoRepository = GetRequiredService<EasyAbp.NotificationService.NotificationInfos.INotificationInfoRepository>();
        var infos = await infoRepository.GetListAsync();
        return infos.Where(i => i.GetInAppTitle() == title).Select(i => i.Id).ToList();
    }

    [Fact]
    public async Task InApp_Sending_Job_Should_Mark_Notification_Success()
    {
        var title = "ut-send-" + Guid.NewGuid().ToString("N")[..8];
        await WithUnitOfWorkAsync(async () =>
        {
            await _dispatcher.SendInAppAsync(new SendInAppNotificationInput
            {
                UserIds = new List<Guid> { AdminUserId },
                Title = title,
                Body = "正文"
            });
        });

        var notificationId = await WithUnitOfWorkAsync(async () =>
            (await _notificationRepository.GetListAsync(
                    n => n.UserId == AdminUserId && n.NotificationMethod == InAppNotificationConsts.NotificationMethod))
                .OrderByDescending(n => n.CreationTime)
                .First().Id);

        await WithUnitOfWorkAsync(async () =>
        {
            var job = GetRequiredService<InAppNotificationSendingJob>();
            await job.ExecuteAsync(new InAppNotificationSendingJobArgs(null, notificationId));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var notification = await _notificationRepository.GetAsync(notificationId);
            notification.Success.ShouldBe(true);
            notification.CompletionTime.ShouldNotBeNull();
        });
    }
}
