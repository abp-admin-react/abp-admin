using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.AuditLogging;
using Volo.Abp.Data;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.AuditLogs;

public abstract class AuditLogHandlingTests<TStartupModule> : AuditLogTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAuditLogAppService _appService;
    private readonly IAuditLogRepository _auditLogRepository;

    protected AuditLogHandlingTests()
    {
        _appService = GetRequiredService<IAuditLogAppService>();
        _auditLogRepository = GetRequiredService<IAuditLogRepository>();
    }

    private async Task<(DateTime? HandledAt, string? ByName, string? Note)> FetchHandledAsync(Guid logId)
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            var log = (await _auditLogRepository.FindAsync(logId))!;
            return (
                log.GetProperty<DateTime?>(AuditLogHandleConsts.HandledAtPropertyName),
                log.GetProperty<string>(AuditLogHandleConsts.HandledByNamePropertyName),
                log.GetProperty<string>(AuditLogHandleConsts.HandledNotePropertyName));
        });
    }

    [Fact]
    public async Task Mark_And_Unmark_Should_Be_Idempotent()
    {
        var log = await CreateAuditLogAsync(DateTime.Now, $"handle-workflow-{Guid.NewGuid():N}", httpStatusCode: 500);

        await _appService.MarkHandledAsync(log.Id, new MarkAuditLogHandledInput { Note = "已重启服务" });
        var (handledAt, byName, note) = await FetchHandledAsync(log.Id);
        handledAt.ShouldNotBeNull();
        byName.ShouldNotBeNull();
        note.ShouldBe("已重启服务");

        await _appService.MarkHandledAsync(log.Id, new MarkAuditLogHandledInput { Note = "结论更新：配置修复" });
        var sameLogCount = (await _auditLogRepository.GetListAsync(x => x.Id == log.Id)).Count;
        sameLogCount.ShouldBe(1);
        (_, _, note) = await FetchHandledAsync(log.Id);
        note.ShouldBe("结论更新：配置修复");

        var detail = await _appService.GetAsync(log.Id);
        detail.IsHandled.ShouldBeTrue();
        detail.HandledBy.ShouldNotBeNull();
        detail.HandledAt.ShouldNotBeNull();
        detail.HandleNote.ShouldBe("结论更新：配置修复");

        await _appService.UnmarkHandledAsync(log.Id);
        await _appService.UnmarkHandledAsync(log.Id);
        var afterUnmark = await _appService.GetAsync(log.Id);
        afterUnmark.IsHandled.ShouldBeFalse();
        afterUnmark.HandledAt.ShouldBeNull();
        afterUnmark.HandleNote.ShouldBeNull();
    }

    [Fact]
    public async Task MarkHandled_Should_Throw_For_Nonexistent_AuditLog()
    {
        await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(() =>
            _appService.MarkHandledAsync(Guid.NewGuid(), new MarkAuditLogHandledInput()));
    }

    [Fact]
    public async Task UnhandledErrorOnly_Should_Respect_HasException_Combination()
    {
        var marker = $"unhandled-hasex-{Guid.NewGuid():N}";
        var statusError = await CreateAuditLogAsync(DateTime.Now, $"{marker}-500", httpStatusCode: 500);
        await CreateAuditLogAsync(DateTime.Now, $"{marker}-ex", httpStatusCode: 200, exceptions: "boom");

        var result = await _appService.GetListAsync(new GetAuditLogListInput
        {
            UnhandledErrorOnly = true,
            HasException = false,
            Url = marker,
            MaxResultCount = 10,
        });

        result.TotalCount.ShouldBe(1);
        result.Items.Single().Id.ShouldBe(statusError.Id);
    }

    [Fact]
    public async Task UnhandledErrorOnly_Should_Validate_Sorting_Whitelist()
    {
        await Should.ThrowAsync<Volo.Abp.Validation.AbpValidationException>(() =>
            _appService.GetListAsync(new GetAuditLogListInput
            {
                UnhandledErrorOnly = true,
                Sorting = "ExecutionTime desc; DROP TABLE AbpAuditLogs",
            }));
    }

    [Fact]
    public async Task AuditLog_Detail_Should_Contain_IpLocation()
    {
        var log = await CreateAuditLogAsync(DateTime.Now, $"ip-loc-{Guid.NewGuid():N}", httpStatusCode: 200);

        var detail = await _appService.GetAsync(log.Id);
        detail.IpLocation.ShouldBe("内网IP");
    }

    [Fact]
    public async Task UnhandledErrorOnly_Should_Exclude_Handled_And_Non_Error_Logs()
    {
        var marker = $"unhandled-{Guid.NewGuid():N}";
        var errorLog = await CreateAuditLogAsync(DateTime.Now, $"{marker}-error", httpStatusCode: 500);
        var exceptionLog = await CreateAuditLogAsync(DateTime.Now, $"{marker}-exception", httpStatusCode: 200, exceptions: "boom");
        var normalLog = await CreateAuditLogAsync(DateTime.Now, $"{marker}-normal", httpStatusCode: 200);

        var before = await _appService.GetListAsync(new GetAuditLogListInput
        {
            UnhandledErrorOnly = true,
            Url = marker,
            MaxResultCount = 10,
        });
        before.Items.Select(x => x.Url).ShouldBe(
            [$"{marker}-exception", $"{marker}-error"], ignoreOrder: true);

        await _appService.MarkHandledAsync(errorLog.Id, new MarkAuditLogHandledInput());
        var after = await _appService.GetListAsync(new GetAuditLogListInput
        {
            UnhandledErrorOnly = true,
            Url = marker,
            MaxResultCount = 10,
        });
        after.TotalCount.ShouldBe(1);
        after.Items.Single().Id.ShouldBe(exceptionLog.Id);

        var normalView = await _appService.GetListAsync(new GetAuditLogListInput
        {
            Url = marker,
            MaxResultCount = 10,
        });
        var handledDto = normalView.Items.Single(x => x.Id == errorLog.Id);
        handledDto.IsHandled.ShouldBeTrue();
        normalView.Items.Single(x => x.Id == exceptionLog.Id).IsHandled.ShouldBeFalse();

        await _appService.UnmarkHandledAsync(errorLog.Id);
    }
}
