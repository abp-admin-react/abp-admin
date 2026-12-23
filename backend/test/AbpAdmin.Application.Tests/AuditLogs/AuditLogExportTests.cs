using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Account;
using AbpAdmin.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Shouldly;
using Volo.Abp.AuditLogging;
using Volo.Abp.BlobStoring;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Emailing;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.AuditLogs;

public abstract class AuditLogExportTests<TStartupModule> : AuditLogTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAuditLogAppService _auditLogAppService;
    private readonly IAuditLogExcelBuilder _excelBuilder;
    private readonly IRepository<AuditLogExcelFile, Guid> _excelFileRepository;
    private readonly IBlobContainer<AuditLogExportBlobContainer> _blobContainer;
    private readonly RecordingEmailSender _emailSender;
    private readonly IStringLocalizer<AbpAdminResource> _localizer;

    protected AuditLogExportTests()
    {
        _auditLogAppService = GetRequiredService<IAuditLogAppService>();
        _excelBuilder = GetRequiredService<IAuditLogExcelBuilder>();
        _excelFileRepository = GetRequiredService<IRepository<AuditLogExcelFile, Guid>>();
        _blobContainer = GetRequiredService<IBlobContainer<AuditLogExportBlobContainer>>();
        _emailSender = (RecordingEmailSender)GetRequiredService<IEmailSender>();
        _localizer = GetRequiredService<IStringLocalizer<AbpAdminResource>>();
    }

    [Fact]
    public async Task BuildAsync_Should_Generate_Excel_With_Chinese_Headers_And_All_Rows()
    {
        var marker = $"/export-test/{Guid.NewGuid():N}";
        await CreateAuditLogAsync(DateTime.UtcNow.AddMinutes(-3), marker, executionDuration: 100);
        await CreateAuditLogAsync(DateTime.UtcNow.AddMinutes(-2), marker, executionDuration: 200);
        await CreateAuditLogAsync(DateTime.UtcNow.AddMinutes(-1), marker, executionDuration: 300);

        var bytes = await WithUnitOfWorkAsync(() =>
            _excelBuilder.BuildAsync(new GetAuditLogListInput { Url = marker }, maxResultCount: 1000));

        bytes.ShouldNotBeNull();
        bytes.Length.ShouldBeGreaterThan(0);

        var rows = ParseExcelRows(bytes);
        rows.Count.ShouldBe(3);
        var firstRow = rows[0];
        firstRow.Keys.ShouldContain("执行时间");
        firstRow.Keys.ShouldContain("用户名");
        firstRow.Keys.ShouldContain("状态码");
        firstRow.Keys.ShouldContain("耗时毫秒");
        firstRow["用户名"].ToString().ShouldBe("admin");
        firstRow["地址"].ToString().ShouldBe(marker);
    }

    [Fact]
    public async Task EnqueueExportAsync_Should_Return_Queued_Status()
    {
        var result = await _auditLogAppService.EnqueueExportAsync(new GetAuditLogListInput());

        result.ShouldNotBeNull();
        result.IsQueued.ShouldBeTrue();
    }

    [Fact]
    public async Task ExportJob_Should_Save_Blob_Insert_Record_And_Send_Email()
    {
        var marker = $"/export-job-test/{Guid.NewGuid():N}";
        await CreateAuditLogAsync(DateTime.UtcNow.AddMinutes(-2), marker);
        await CreateAuditLogAsync(DateTime.UtcNow.AddMinutes(-1), marker);
        _emailSender.Clear();

        var job = GetRequiredService<AuditLogExportJob>();
        var args = new AuditLogExportJobArgs
        {
            TenantId = null,
            UserId = AdminUserId,
            Email = "audit-export@test.local",
            Filter = new GetAuditLogListInput { Url = marker }
        };

        await WithUnitOfWorkAsync(() => job.ExecuteAsync(args));

        var excelFile = await WithUnitOfWorkAsync(async () =>
        {
            var queryable = await _excelFileRepository.GetQueryableAsync();
            return await _excelFileRepository.AsyncExecuter.FirstOrDefaultAsync(
                queryable.Where(x => x.CreatorId == AdminUserId && x.FileName.StartsWith("audit-logs-"))
                    .OrderByDescending(x => x.CreationTime));
        });
        excelFile.ShouldNotBeNull();

        (await _blobContainer.ExistsAsync(excelFile.Id.ToString())).ShouldBeTrue();
        var bytes = await _blobContainer.GetAllBytesAsync(excelFile.Id.ToString());
        ParseExcelRows(bytes).Count.ShouldBe(2);

        var expectedSubject = _localizer["AuditLogExport:EmailSubject"].Value;
        _emailSender.SentMessages.ShouldContain(x =>
            x.To == "audit-export@test.local" && x.Subject == expectedSubject);
    }

    [Fact]
    public async Task GetExportFile_Should_Return_Forbid_For_Other_Users_File()
    {
        var fileId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _excelFileRepository.InsertAsync(new AuditLogExcelFile(
                fileId, "audit-logs-other.xlsx", tenantId: null, creatorId: Guid.NewGuid()));
        });
        await _blobContainer.SaveAsync(fileId.ToString(), new byte[] { 1, 2, 3 });

        var controller = CreateExportController();

        var result = await controller.GetExportFileAsync(fileId);

        result.ShouldBeOfType<ForbidResult>();
    }

    [Fact]
    public async Task GetExportFile_Should_Return_NotFound_For_Unknown_Id()
    {
        var controller = CreateExportController();

        var result = await controller.GetExportFileAsync(Guid.NewGuid());

        result.ShouldBeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetExportFile_Should_Return_NotFound_When_Blob_Missing()
    {
        var fileId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _excelFileRepository.InsertAsync(new AuditLogExcelFile(
                fileId, "audit-logs-admin-orphan.xlsx", tenantId: null, creatorId: AdminUserId));
        });

        var controller = CreateExportController();

        var result = await controller.GetExportFileAsync(fileId);

        result.ShouldBeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetExportFile_Should_Return_File_For_Owner()
    {
        var fileId = Guid.NewGuid();
        var content = new byte[] { 9, 8, 7 };
        await WithUnitOfWorkAsync(async () =>
        {
            await _excelFileRepository.InsertAsync(new AuditLogExcelFile(
                fileId, "audit-logs-mine.xlsx", tenantId: null, creatorId: AdminUserId));
        });
        await _blobContainer.SaveAsync(fileId.ToString(), content);

        var controller = CreateExportController();

        var result = await controller.GetExportFileAsync(fileId);

        var fileResult = result.ShouldBeOfType<FileContentResult>();
        fileResult.FileContents.ShouldBe(content);
        fileResult.FileDownloadName.ShouldBe("audit-logs-mine.xlsx");
    }

    private AuditLogExportController CreateExportController()
    {
        var controller = new AuditLogExportController(
            _excelFileRepository,
            _blobContainer,
            _excelBuilder,
            GetRequiredService<AbpAdmin.RateLimiting.IOperationRateLimitingChecker>())
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
        };
        return controller;
    }
}
