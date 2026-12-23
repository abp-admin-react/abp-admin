using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.AuditLogs;
using AbpAdmin.Grids;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;
using Xunit;

namespace AbpAdmin.ScheduledJobs;

public abstract class ScheduledJobAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IScheduledJobAppService _appService;
    private readonly IRepository<ScheduledJob, Guid> _jobRepository;
    private readonly IRepository<ScheduledJobExecution, Guid> _executionRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDistributedCache<string> _triggerCache;
    private readonly ICurrentUser _currentUser;
    private readonly RecordingScheduledJobScheduler _scheduler;

    protected ScheduledJobAppServiceTests()
    {
        _appService = GetRequiredService<IScheduledJobAppService>();
        _jobRepository = GetRequiredService<IRepository<ScheduledJob, Guid>>();
        _executionRepository = GetRequiredService<IRepository<ScheduledJobExecution, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _triggerCache = GetRequiredService<IDistributedCache<string>>();
        _currentUser = GetRequiredService<ICurrentUser>();
        _scheduler = (RecordingScheduledJobScheduler)GetRequiredService<IScheduledJobScheduler>();
    }

    private async Task CleanupAsync()
    {
        _scheduler.Clear();
        await WithUnitOfWorkAsync(async () =>
        {
            await _executionRepository.DeleteAsync(_ => true);
            await _jobRepository.DeleteAsync(_ => true);
        });
    }

    private static CreateScheduledJobDto CreateInput(string name, string cron = "0 0 3 * * ?")
    {
        return new CreateScheduledJobDto
        {
            Name = name,
            JobType = AuditLogCleanupJobHandler.JobTypeName,
            CronExpression = cron,
            IsEnabled = false,
            Description = "测试作业"
        };
    }

    [Fact]
    public async Task CreateAsync_Should_Create_Job()
    {
        await CleanupAsync();

        var result = await _appService.CreateAsync(CreateInput("test-job"));

        result.Id.ShouldNotBe(Guid.Empty);
        result.Name.ShouldBe("test-job");
        result.IsEnabled.ShouldBeFalse();

        var job = await _jobRepository.GetAsync(result.Id);
        job.CronExpression.ShouldBe("0 0 3 * * ?");

        _scheduler.Contains("Schedule", result.Id).ShouldBeFalse();
    }

    [Fact]
    public async Task QueryAsync_Searches_The_Localized_Default_Name_Without_Renaming_Custom_Jobs()
    {
        await CleanupAsync();
        var input = CreateInput("custom");
        var custom = await _appService.CreateAsync(input);
        custom.DisplayName.ShouldBe("custom");
        input.Name = input.JobType;
        var builtIn = await _appService.CreateAsync(input);
        var title = (await _appService.GetJobTypesAsync()).Items.Single(t => t.JobType == input.JobType).DisplayName;
        builtIn.Name.ShouldBe(input.JobType);
        builtIn.DisplayName.ShouldBe(title);
        title.ShouldNotBe(builtIn.Name);
        var page = await _appService.QueryAsync(new GridQueryInput { Keyword = title });
        page.Items.Single().Id.ShouldBe(builtIn.Id);
    }

    [Fact]
    public async Task QueryAsync_Searches_Chinese_Remarks_Before_Paging_Within_The_Current_Tenant()
    {
        await CleanupAsync();
        var input = CreateInput("audit");
        input.Description = "核对用户余额和流水";
        var expected = await _appService.CreateAsync(input);
        var other = CreateInput("other");
        other.Description = null;
        other.Payload = """{"key":"用户余额"}""";
        await _appService.CreateAsync(other);

        var query = new GridQueryInput { Keyword = "用户余额", MaxResultCount = 1 };
        var result = await _appService.QueryAsync(query);
        result.TotalCount.ShouldBe(1);
        result.Items.Single().Id.ShouldBe(expected.Id);
        result.Items.Single().Description.ShouldBe(input.Description);

        using (_currentTenant.Change(Guid.NewGuid()))
        {
            (await _appService.QueryAsync(query)).TotalCount.ShouldBe(0);
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_Unix5Field_Cron()
    {
        await CleanupAsync();

        var exception = await Should.ThrowAsync<BusinessException>(
            _appService.CreateAsync(CreateInput("bad-cron-job", "0 3 * * *")));

        exception.Code.ShouldBe("AbpAdmin:InvalidCronExpression");
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_DayOfWeek_Star_Cron()
    {
        await CleanupAsync();

        var exception = await Should.ThrowAsync<BusinessException>(
            _appService.CreateAsync(CreateInput("bad-cron-job-2", "0 0 3 * * *")));

        exception.Code.ShouldBe("AbpAdmin:InvalidCronExpression");
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_Duplicate_Name()
    {
        await CleanupAsync();

        await _appService.CreateAsync(CreateInput("dup-job"));

        var exception = await Should.ThrowAsync<BusinessException>(
            _appService.CreateAsync(CreateInput("dup-job")));

        exception.Code.ShouldBe("AbpAdmin:ScheduledJobNameAlreadyExists");
    }

    [Fact]
    public async Task UpdateAsync_Should_Update_Cron_And_Reject_Invalid_Cron()
    {
        await CleanupAsync();

        var created = await _appService.CreateAsync(CreateInput("update-job"));

        var updated = await _appService.UpdateAsync(created.Id, new UpdateScheduledJobDto
        {
            Name = "update-job",
            CronExpression = "0 */30 * * * ?",
            Description = "改 cron"
        });

        updated.CronExpression.ShouldBe("0 */30 * * * ?");

        await Should.ThrowAsync<BusinessException>(
            _appService.UpdateAsync(created.Id, new UpdateScheduledJobDto
            {
                Name = "update-job",
                CronExpression = "0 3 * * *"
            }));
    }

    [Fact]
    public async Task SetEnabledAsync_Should_Schedule_And_Unschedule()
    {
        await CleanupAsync();

        var created = await _appService.CreateAsync(CreateInput("toggle-job"));

        var enabled = await _appService.SetEnabledAsync(created.Id, true);
        enabled.IsEnabled.ShouldBeTrue();
        _scheduler.Contains("Schedule", created.Id).ShouldBeTrue();

        var disabled = await _appService.SetEnabledAsync(created.Id, false);
        disabled.IsEnabled.ShouldBeFalse();
        _scheduler.Contains("Unschedule", created.Id).ShouldBeTrue();
    }

    [Fact]
    public async Task DeleteAsync_Should_Unschedule()
    {
        await CleanupAsync();

        var created = await _appService.CreateAsync(CreateInput("delete-job"));
        await _appService.SetEnabledAsync(created.Id, true);

        await _appService.DeleteAsync(created.Id);

        _scheduler.Contains("Unschedule", created.Id).ShouldBeTrue();
        (await _jobRepository.FindAsync(created.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TriggerAsync_Should_Reject_Disabled_Job()
    {
        await CleanupAsync();

        var created = await _appService.CreateAsync(CreateInput("trigger-disabled-job"));

        var exception = await Should.ThrowAsync<BusinessException>(
            _appService.TriggerAsync(created.Id));

        exception.Code.ShouldBe("AbpAdmin:ScheduledJobDisabled");
    }

    [Fact]
    public async Task TriggerAsync_Should_Call_Scheduler_For_Enabled_Job()
    {
        await CleanupAsync();

        var created = await _appService.CreateAsync(CreateInput("trigger-job"));
        await _appService.SetEnabledAsync(created.Id, true);

        await _appService.TriggerAsync(created.Id);

        _scheduler.Contains("Trigger", created.Id).ShouldBeTrue();
    }

    [Fact]
    public async Task TriggerAsync_Should_Write_Trigger_Key_In_Host_Context()
    {
        await CleanupAsync();

        var tenantId = Guid.NewGuid();
        Guid jobId;
        using (_currentTenant.Change(tenantId))
        {
            var created = await _appService.CreateAsync(CreateInput("tenant-trigger-job"));
            await _appService.SetEnabledAsync(created.Id, true);
            jobId = created.Id;
        }

        var adminId = _currentUser.GetId();
        using (_currentTenant.Change(tenantId))
        {
            await _appService.TriggerAsync(jobId);
        }

        string? stored;
        using (_currentTenant.Change(null))
        {
            stored = await _triggerCache.GetAsync(ScheduledJobScheduler.TriggeredByCacheKey(jobId));
        }

        stored.ShouldBe(adminId.ToString());
    }

    [Fact]
    public async Task PreviewCronAsync_Should_Return_Next_5_Days_At_3Am()
    {
        var result = await _appService.PreviewCronAsync("0 0 3 * * ?");

        result.IsValid.ShouldBeTrue();
        result.NextFireTimes.Length.ShouldBe(5);

        foreach (var fireTime in result.NextFireTimes)
        {
            var local = fireTime.ToLocalTime();
            local.Hour.ShouldBe(3);
            local.Minute.ShouldBe(0);
            local.Second.ShouldBe(0);
        }

        for (var i = 1; i < result.NextFireTimes.Length; i++)
        {
            (result.NextFireTimes[i] - result.NextFireTimes[i - 1]).ShouldBe(TimeSpan.FromDays(1));
        }
    }

    [Fact]
    public async Task PreviewCronAsync_Should_Return_Invalid_For_Bad_Expression()
    {
        var result = await _appService.PreviewCronAsync("0 3 * * *");

        result.IsValid.ShouldBeFalse();
        result.ErrorMessage.ShouldNotBeNullOrWhiteSpace();
        result.ErrorMessage.ShouldNotBe("AbpAdmin:InvalidCronExpression");
    }

    [Fact]
    public async Task PreviewCronAsync_Should_Return_Invalid_Not_500_For_Malformed_Expression()
    {
        var result = await _appService.PreviewCronAsync("bad cron !!");

        result.IsValid.ShouldBeFalse();
        result.NextFireTimes.ShouldBeEmpty();
        result.ErrorMessage.ShouldNotBeNullOrWhiteSpace();
        result.ErrorMessage.ShouldNotContain("{Expression}");
    }

    [Fact]
    public async Task PreviewCronAsync_Should_Return_Invalid_Not_500_For_Out_Of_Range_Value()
    {
        var result = await _appService.PreviewCronAsync("0 0 25 * * ?");

        result.IsValid.ShouldBeFalse();
        result.NextFireTimes.ShouldBeEmpty();
        result.ErrorMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_Out_Of_Range_Cron_As_Business_Error()
    {
        var exception = await Should.ThrowAsync<BusinessException>(async () =>
        {
            await _appService.CreateAsync(CreateInput("越界值回归", "0 0 25 * * ?"));
        });

        exception.Code.ShouldBe("AbpAdmin:InvalidCronExpression");
    }

    [Fact]
    public async Task PreviewCronAsync_Should_Return_Chinese_Error_Under_ZhHans()
    {
        using (CultureHelper.Use("zh-Hans"))
        {
            var result = await _appService.PreviewCronAsync("0 3 * * *");

            result.IsValid.ShouldBeFalse();
            result.ErrorMessage.ShouldNotBeNull();
            result.ErrorMessage.ShouldContain("Quartz 需要 7 段");
        }
    }

    [Fact]
    public async Task GetJobTypesAsync_Should_Return_BuiltIn_Handlers()
    {
        var result = await _appService.GetJobTypesAsync();

        var jobTypes = result.Items.Select(x => x.JobType).ToList();
        jobTypes.ShouldContain("AbpAdmin.AuditLogCleanup");
        jobTypes.ShouldContain("AbpAdmin.AuditLogExportCleanup");
        jobTypes.ShouldContain("AbpAdmin.LanguageSync");
        jobTypes.ShouldContain("AbpAdmin.GdprRequestCleanup");
        jobTypes.ShouldContain("AbpAdmin.ScheduledJobExecutionCleanup");
        jobTypes.ShouldContain("AbpAdmin.ThumbnailBackfill");
        jobTypes.ShouldContain("AbpAdmin.BroadcastNotificationWatchdog");
        result.Items.ShouldAllBe(x => !string.IsNullOrWhiteSpace(x.DisplayName));
    }

    [Fact]
    public async Task GetExecutionsAsync_Should_Return_Executions_Of_Job()
    {
        await CleanupAsync();

        var created = await _appService.CreateAsync(CreateInput("history-job"));

        await WithUnitOfWorkAsync(async () =>
        {
            await _executionRepository.InsertAsync(new ScheduledJobExecution(
                Guid.NewGuid(), null, created.Id,
                DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow,
                success: true, message: null, durationMs: 1000,
                creationTime: DateTime.UtcNow));
        });

        var result = await _appService.GetExecutionsAsync(created.Id,
            new PagedAndSortedResultRequestDto { MaxResultCount = 10 });

        result.TotalCount.ShouldBe(1);
        result.Items[0].ScheduledJobId.ShouldBe(created.Id);
        result.Items[0].Success.ShouldBeTrue();
    }

    [Fact]
    public async Task GetListAsync_Should_Isolate_By_Tenant()
    {
        await CleanupAsync();

        var hostJob = await _appService.CreateAsync(CreateInput("host-job"));
        var tenantId = Guid.NewGuid();

        using (_currentTenant.Change(tenantId))
        {
            var tenantList = await _appService.GetListAsync(new GetScheduledJobsInput
            {
                MaxResultCount = 10
            });
            tenantList.TotalCount.ShouldBe(0);

            await _appService.CreateAsync(CreateInput("tenant-job"));
        }

        var hostList = await _appService.GetListAsync(new GetScheduledJobsInput
        {
            MaxResultCount = 10
        });
        hostList.TotalCount.ShouldBe(1);
        hostList.Items[0].Id.ShouldBe(hostJob.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Job_List_Respects_Host_Only_Types_Without_Removing_Stored_Jobs_Or_History(bool tenant)
    {
        using (_currentTenant.Change(tenant ? Guid.NewGuid() : null))
        {
            await CleanupAsync();
            var normal = await _appService.CreateAsync(CreateInput("normal-job"));
            var watchdogId = Guid.Empty;
            await WithUnitOfWorkAsync(async () =>
            {
                foreach (var type in HostOnlyScheduledJobTypes.All)
                {
                    var job = new ScheduledJob(Guid.NewGuid(), _currentTenant.Id, type, type,
                        "0 */15 * * * ?", "legacy host-only seed", false);
                    await _jobRepository.InsertAsync(job);
                    if (type == ScheduledJobConsts.BroadcastNotificationWatchdogJobType) watchdogId = job.Id;
                }
                await _executionRepository.InsertAsync(new ScheduledJobExecution(Guid.NewGuid(), _currentTenant.Id,
                    watchdogId, DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow, true, "legacy execution", 1000, DateTime.UtcNow));
            });

            var list = await _appService.GetListAsync(new GetScheduledJobsInput { MaxResultCount = 100 });
            list.Items.ShouldContain(x => x.Id == normal.Id);
            list.TotalCount.ShouldBe(tenant ? 1 : HostOnlyScheduledJobTypes.All.Count + 1);
            if (tenant) list.Items.ShouldNotContain(x => HostOnlyScheduledJobTypes.All.Contains(x.JobType));
            else list.Items.Count(x => HostOnlyScheduledJobTypes.All.Contains(x.JobType)).ShouldBe(HostOnlyScheduledJobTypes.All.Count);

            var filtered = await _appService.GetListAsync(new GetScheduledJobsInput
            {
                JobType = ScheduledJobConsts.BroadcastNotificationWatchdogJobType, MaxResultCount = 10
            });
            filtered.TotalCount.ShouldBe(tenant ? 0 : 1);
            var secondPage = await _appService.GetListAsync(new GetScheduledJobsInput { SkipCount = 1, MaxResultCount = 1 });
            secondPage.Items.Count.ShouldBe(tenant ? 0 : 1);

            (await _jobRepository.GetCountAsync()).ShouldBe(HostOnlyScheduledJobTypes.All.Count + 1);
            (await _appService.GetAsync(watchdogId)).Id.ShouldBe(watchdogId);
            var history = await _appService.GetExecutionsAsync(watchdogId, new PagedAndSortedResultRequestDto { MaxResultCount = 10 });
            history.TotalCount.ShouldBe(1);
            history.Items.Single().Message.ShouldBe("legacy execution");
        }
    }

    [Fact]
    public async Task Tenant_Seed_And_Type_Options_Should_Only_Offer_Tenant_Work()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var seed = GetRequiredService<ScheduledJobDataSeedContributor>();
            var context = new DataSeedContext(_currentTenant.Id);
            await seed.SeedAsync(context);
            await seed.SeedAsync(context);

            var row = (await _jobRepository.GetListAsync()).Single();
            row.JobType.ShouldBe(AuditLogCleanupJobHandler.JobTypeName);
            row.IsEnabled.ShouldBeFalse();
            var types = (await _appService.GetJobTypesAsync()).Items.Select(t => t.JobType).ToArray();
            types.ShouldContain(AuditLogCleanupJobHandler.JobTypeName);
            types.ShouldContain(ScheduledJobConsts.HttpProbeJobType);
            types.ShouldNotContain(type => HostOnlyScheduledJobTypes.All.Contains(type));
        }
    }

    [Fact]
    public async Task Queued_Platform_Work_In_A_Tenant_Should_Unregister_Without_Executing_Or_Modifying_The_Row()
    {
        var job = new ScheduledJob(Guid.NewGuid(), Guid.NewGuid(), "legacy-enabled",
            "AbpAdmin.ScheduledJobExecutionCleanup", "0 0 2 * * ?", isEnabled: true);
        using (_currentTenant.Change(job.TenantId))
        {
            await WithUnitOfWorkAsync(() => _jobRepository.InsertAsync(job));
        }

        var workers = Substitute.For<IDynamicBackgroundWorkerManager>();
        var scheduler = new ScheduledJobScheduler(workers, Substitute.For<IAbpDistributedLock>());
        await scheduler.RunOnceAsync(job.Id, GetRequiredService<IServiceProvider>(), CancellationToken.None);

        await workers.Received(1).RemoveAsync(
            ScheduledJobScheduler.WorkerNamePrefix + job.Id.ToString("N"), CancellationToken.None);
        using (_currentTenant.Change(job.TenantId))
        {
            var stored = await _jobRepository.GetAsync(job.Id);
            stored.IsEnabled.ShouldBeTrue();
            stored.LastRunTime.ShouldBeNull();
            (await _executionRepository.GetCountAsync()).ShouldBe(0);
        }
    }

    [Theory]
    [InlineData(ScheduledJobConsts.BroadcastNotificationWatchdogJobType)]
    [InlineData("AbpAdmin.LanguageSync")]
    [InlineData("AbpAdmin.AuditLogExportCleanup")]
    [InlineData("AbpAdmin.GdprRequestCleanup")]
    [InlineData("AbpAdmin.ScheduledJobExecutionCleanup")]
    [InlineData("AbpAdmin.ThumbnailBackfill")]
    public async Task Tenant_Cannot_Create_Change_Delete_Enable_Or_Trigger_Platform_Jobs(string type)
    {
        await CleanupAsync();
        var tenantId = Guid.NewGuid();

        using (_currentTenant.Change(tenantId))
        {
            var input = CreateInput("platform-job");
            input.JobType = type;
            var create = await Should.ThrowAsync<BusinessException>(() => _appService.CreateAsync(input));
            create.Code.ShouldBe(AbpAdminDomainErrorCodes.HostSideOnly);

            var legacy = new ScheduledJob(Guid.NewGuid(), tenantId, "legacy", type,
                "0 */15 * * * ?", "旧租户配置", isEnabled: true);
            await WithUnitOfWorkAsync(() => _jobRepository.InsertAsync(legacy));

            var rows = await _appService.QueryAsync(new GridQueryInput { Keyword = "旧租户配置" });
            rows.TotalCount.ShouldBe(0);
            var update = await Should.ThrowAsync<BusinessException>(() =>
                _appService.UpdateAsync(legacy.Id, new UpdateScheduledJobDto
                {
                    Name = "legacy",
                    CronExpression = "0 */10 * * * ?"
                }));
            update.Code.ShouldBe(AbpAdminDomainErrorCodes.HostSideOnly);
            var enable = await Should.ThrowAsync<BusinessException>(() => _appService.SetEnabledAsync(legacy.Id, true));
            enable.Code.ShouldBe(AbpAdminDomainErrorCodes.HostSideOnly);
            var trigger = await Should.ThrowAsync<BusinessException>(() => _appService.TriggerAsync(legacy.Id));
            trigger.Code.ShouldBe(AbpAdminDomainErrorCodes.HostSideOnly);
            var delete = await Should.ThrowAsync<BusinessException>(() => _appService.DeleteAsync(legacy.Id));
            delete.Code.ShouldBe(AbpAdminDomainErrorCodes.HostSideOnly);
            _scheduler.Calls.ShouldBeEmpty();
            (await _jobRepository.GetAsync(legacy.Id)).IsEnabled.ShouldBeTrue();
        }
    }
}
