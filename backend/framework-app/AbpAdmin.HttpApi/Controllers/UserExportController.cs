using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.AuditLogs;
using AbpAdmin.DataScopes;
using AbpAdmin.HttpApi.ClientErrors;
using AbpAdmin.Grids;
using AbpAdmin.Identity;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.BlobStoring;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Linq;
using Volo.Abp.Users;

namespace AbpAdmin.Controllers;

[Route("api/app/identity-user-admin")]
[Authorize(IdentityPermissions.Users.Default)]
[Authorize(AbpAdminPermissions.Identity.Users.Export)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class UserExportController : AbpController
{
    private readonly IAdminGridProjections _grids;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IUserExcelBuilder _excelBuilder;
    private readonly IRepository<UserExcelFile, Guid> _excelFileRepository;
    private readonly IBlobContainer<UserExportBlobContainer> _blobContainer;
    private readonly IPermissionChecker _permissionChecker;

    public UserExportController(
        IAdminGridProjections grids,
        IAsyncQueryableExecuter asyncExecuter,
        IUserExcelBuilder excelBuilder,
        IRepository<UserExcelFile, Guid> excelFileRepository,
        IBlobContainer<UserExportBlobContainer> blobContainer,
        IPermissionChecker permissionChecker)
    {
        _grids = grids;
        _asyncExecuter = asyncExecuter;
        _excelBuilder = excelBuilder;
        _excelFileRepository = excelFileRepository;
        _blobContainer = blobContainer;
        _permissionChecker = permissionChecker;
    }

    /// <summary>同步导出最多 1000 条用户记录，超出时请使用后台导出。</summary>
    [HttpGet("export")]
    public async Task<IActionResult> ExportAsync([FromQuery] string? filter)
    {
        var query = new GridQueryInput { Keyword = filter };
        var fields = await EmployeeFields.ReadAsync(_permissionChecker);
        var asOf = new DateTimeOffset(Clock.Now);
        var count = await _excelBuilder.CountGridAsync(query, fields, asOf, HttpContext.RequestAborted);
        if (count > AuditLogExportConsts.SyncThreshold)
            throw new Volo.Abp.BusinessException("AbpAdmin:Export:SyncThresholdExceeded");

        var file = await _excelBuilder.BuildGridAsync(query, (int)count, fields, asOf, HttpContext.RequestAborted);
        var fileName = $"users-{Clock.Now:yyyyMMdd-HHmmss}.xlsx";
        return File(
            file.Bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    /// <summary>按当前筛选条件导出。主动选择后台导出或超过同步阈值时返回 202。</summary>
    [HttpPost("export-query")]
    public async Task<IActionResult> ExportQueryAsync(
        [FromBody] GridQueryInput query, [FromServices] IBackgroundJobManager jobs, [FromQuery] bool background = false)
    {
        var fields = await EmployeeFields.ReadAsync(_permissionChecker);
        var asOf = new DateTimeOffset(Clock.Now);
        var cancellationToken = HttpContext.RequestAborted;
        var count = await _excelBuilder.CountGridAsync(query, fields, asOf, cancellationToken);
        if (background || count > AuditLogExportConsts.SyncThreshold)
        {
            await jobs.EnqueueAsync(new UserExportJobArgs
            {
                TenantId = CurrentTenant.Id,
                UserId = CurrentUser.GetId(),
                GridQuery = query,
                MaskSensitive = !fields.Contact,
                IncludeSecurity = fields.Security,
                AccessDigest = await UserExportJobArgs.GetAccessDigestAsync(
                    LazyServiceProvider.LazyGetRequiredService<ICurrentDataScopeProvider>()),
                StatusAsOf = asOf
            });
            return Accepted(UserExportResultDto.Queued());
        }

        var file = await _excelBuilder.BuildGridAsync(query, (int)count, fields, asOf, cancellationToken);
        return File(file.Bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"users-{Clock.Now:yyyyMMdd-HHmmss}.xlsx");
    }

    [HttpGet("export-files")]
    public async Task<List<UserExportFileDto>> GetExportFilesAsync()
    {
        var owner = CurrentUser.GetId();
        var tenant = CurrentTenant.Id;
        var query = (await _excelFileRepository.GetQueryableAsync())
            .Where(f => f.CreatorId == owner && f.TenantId == tenant)
            .OrderByDescending(f => f.CreationTime).ThenByDescending(f => f.Id)
            .Take(20).Select(f => new UserExportFileDto(f.Id, f.FileName, f.CreationTime));
        return await _asyncExecuter.ToListAsync(query, HttpContext.RequestAborted);
    }

    [HttpGet("export-file/{id}")]
    public async Task<IActionResult> GetExportFileAsync(Guid id)
    {
        var excelFile = await _excelFileRepository.FindAsync(id);
        if (excelFile == null || excelFile.CreatorId != CurrentUser.GetId() || excelFile.TenantId != CurrentTenant.Id ||
            excelFile.AccessSnapshot == null || ReadAccess(excelFile.AccessSnapshot) is not { } access)
            return ClientErrorActionResults.EmptyForbidden();

        var fields = await EmployeeFields.ReadAsync(_permissionChecker);
        if ((!fields.Contact && access.Contacts.Length > 0) || (!fields.Security && access.Security.Length > 0))
            return ClientErrorActionResults.EmptyForbidden();

        var allowed = (await _grids.UsersAsync()).Where(r => r.CanExport && access.Rows.Contains(r.User.Id)
            && (r.CanViewContact || !access.Contacts.Contains(r.User.Id))
            && (r.CanViewSecurity || !access.Security.Contains(r.User.Id)));
        if (await _asyncExecuter.CountAsync(allowed, HttpContext.RequestAborted) != access.Rows.Length)
            return ClientErrorActionResults.EmptyForbidden();

        var bytes = await _blobContainer.GetAllBytesOrNullAsync(id.ToString(), HttpContext.RequestAborted);
        if (bytes == null) return ClientErrorActionResults.EmptyNotFound();

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            excelFile.FileName);
    }

    private static UserExportAccess? ReadAccess(string snapshot)
    {
        try
        {
            using var document = JsonDocument.Parse(snapshot, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (root.TryGetProperty("Fields", out var fields))
            {
                if (root.GetPropertyCount() != 2 || fields.GetPropertyCount() != 2) return null;
                _ = fields.GetProperty("Contact").GetBoolean();
                var ids = root.GetProperty("UserIds").Deserialize<Guid[]>();
                return ids == null ? null : new UserExportAccess(ids, ids, fields.GetProperty("Security").GetBoolean() ? ids : []);
            }
            if (root.GetPropertyCount() != 3) return null;
            var access = root.Deserialize<UserExportAccess>();
            if (access is not { Rows: not null, Contacts: not null, Security: not null } ||
                access.Contacts.Concat(access.Security).Except(access.Rows).Any()) return null;
            return access;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }
}
