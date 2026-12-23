using System;
using System.Threading.Tasks;
using AbpAdmin.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Localization;
using Volo.Abp.AuditLogging;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BlobStoring;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Emailing;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace AbpAdmin.AuditLogs;

[BackgroundJobName("abpadmin.audit-log-export")]
public class AuditLogExportJobArgs
{
    public Guid? TenantId { get; set; }

    public Guid UserId { get; set; }

    public string Email { get; set; } = default!;

    public GetAuditLogListInput Filter { get; set; } = default!;
}

public class AuditLogExportJob : AsyncBackgroundJob<AuditLogExportJobArgs>, ITransientDependency
{
    private readonly AuditLogExcelBuilder _excelBuilder;
    private readonly ICurrentTenant _currentTenant;
    private readonly IRepository<AuditLogExcelFile, Guid> _auditLogExcelFileRepository;
    private readonly IBlobContainer<AuditLogExportBlobContainer> _blobContainer;
    private readonly IEmailSender _emailSender;
    private readonly IStringLocalizer<AbpAdminResource> _localizer;
    private readonly ILogger<AuditLogExportJob> _logger;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;

    public AuditLogExportJob(
        AuditLogExcelBuilder excelBuilder,
        ICurrentTenant currentTenant,
        IRepository<AuditLogExcelFile, Guid> auditLogExcelFileRepository,
        IBlobContainer<AuditLogExportBlobContainer> blobContainer,
        IEmailSender emailSender,
        IStringLocalizer<AbpAdminResource> localizer,
        ILogger<AuditLogExportJob> logger,
        IGuidGenerator guidGenerator,
        IClock clock)
    {
        _excelBuilder = excelBuilder;
        _currentTenant = currentTenant;
        _auditLogExcelFileRepository = auditLogExcelFileRepository;
        _blobContainer = blobContainer;
        _emailSender = emailSender;
        _localizer = localizer;
        _logger = logger;
        _guidGenerator = guidGenerator;
        _clock = clock;
    }

    public override async Task ExecuteAsync(AuditLogExportJobArgs args)
    {
        using (_currentTenant.Change(args.TenantId))
        {
            var totalCount = await _excelBuilder.CountAsync(args.Filter);
            var truncated = totalCount > AuditLogExportConsts.AsyncMaxRows;
            var bytes = await _excelBuilder.BuildAsync(
                args.Filter,
                maxResultCount: truncated ? AuditLogExportConsts.AsyncMaxRows : (int)totalCount);

            var fileName = $"audit-logs-{_clock.Now:yyyyMMdd-HHmmss}.xlsx";
            var excelFileId = _guidGenerator.Create();
            var blobName = excelFileId.ToString();

            var excelFile = new AuditLogExcelFile(
                excelFileId,
                fileName,
                args.TenantId,
                args.UserId);

            await _auditLogExcelFileRepository.InsertAsync(excelFile, autoSave: true);

            try
            {
                await _blobContainer.SaveAsync(blobName, bytes);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Saving audit log export blob {BlobName} failed, compensating by deleting the inserted record {RecordId}.",
                    blobName, excelFileId);
                try
                {
                    await _auditLogExcelFileRepository.DeleteAsync(excelFile, autoSave: true);
                }
                catch (Exception compensateEx)
                {
                    _logger.LogWarning(compensateEx,
                        "Compensating delete of audit log export record {RecordId} also failed; it may need manual cleanup.",
                        excelFileId);
                }

                throw;
            }

            try
            {
                var body = truncated
                    ? _localizer["AuditLogExport:EmailBodyTruncated", AuditLogExportConsts.AsyncMaxRows, fileName]
                    : _localizer["AuditLogExport:EmailBody", fileName];

                await _emailSender.SendAsync(
                    args.Email,
                    _localizer["AuditLogExport:EmailSubject"],
                    body);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Audit log export succeeded but the notification email failed. File {FileName} is still downloadable from the export list.",
                    fileName);
            }
        }
    }
}
