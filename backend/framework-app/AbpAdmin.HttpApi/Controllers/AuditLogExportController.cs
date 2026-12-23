using System;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.HttpApi.ClientErrors;
using AbpAdmin.Permissions;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AuditLogging;
using Volo.Abp.BlobStoring;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Users;
using Volo.Abp;

namespace AbpAdmin.AuditLogs;

[Route("api/app/audit-log")]
[Authorize(AbpAdminPermissions.AuditLogs.Export)]
public class AuditLogExportController : AbpController
{
    private readonly IRepository<AuditLogExcelFile, Guid> _auditLogExcelFileRepository;
    private readonly IBlobContainer<AuditLogExportBlobContainer> _blobContainer;
    private readonly IAuditLogExcelBuilder _excelBuilder;
    private readonly IOperationRateLimitingChecker _rateLimitingChecker;

    public AuditLogExportController(
        IRepository<AuditLogExcelFile, Guid> auditLogExcelFileRepository,
        IBlobContainer<AuditLogExportBlobContainer> blobContainer,
        IAuditLogExcelBuilder excelBuilder,
        IOperationRateLimitingChecker rateLimitingChecker)
    {
        _auditLogExcelFileRepository = auditLogExcelFileRepository;
        _blobContainer = blobContainer;
        _excelBuilder = excelBuilder;
        _rateLimitingChecker = rateLimitingChecker;
    }

    /// <summary>同步导出最多 1000 条审计日志，超出时请使用后台导出。</summary>
    [HttpGet("export")]
    public async Task<IActionResult> ExportAsync([FromQuery] GetAuditLogListInput input)
    {
        await _rateLimitingChecker.CheckAsync(
            OperationRateLimitingPolicyNames.AuditLogExport,
            CurrentUser.Id.ToString());

        var count = await _excelBuilder.CountAsync(input);

        if (count > AuditLogExportConsts.SyncThreshold)
        {
            throw new BusinessException("AbpAdmin:Export:SyncThresholdExceeded");
        }

        var bytes = await _excelBuilder.BuildAsync(input, maxResultCount: (int)count);
        var fileName = $"audit-logs-{DateTime.UtcNow:yyyyMMdd-HHmmss}.xlsx";

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpPost("export-query")]
    public Task<IActionResult> ExportQueryAsync([FromBody] GridQueryInput input)
        => ExportAsync(new GetAuditLogListInput { Grid = input });

    [HttpGet("export-file/{id}")]
    public async Task<IActionResult> GetExportFileAsync(Guid id)
    {
        var excelFile = await _auditLogExcelFileRepository.FindAsync(id);
        if (excelFile == null)
        {
            return ClientErrorActionResults.EmptyNotFound();
        }

        if (excelFile.CreatorId != CurrentUser.GetId())
        {
            return ClientErrorActionResults.EmptyForbidden();
        }

        byte[] bytes;
        try
        {
            bytes = await _blobContainer.GetAllBytesAsync(id.ToString());
        }
        catch (AbpException ex)
        {
            Logger.LogWarning(ex,
                "Export file record {RecordId} exists but its blob is missing; returning 404.", id);
            return ClientErrorActionResults.EmptyNotFound();
        }

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            excelFile.FileName);
    }
}
