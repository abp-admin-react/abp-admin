using System;
using System.Threading.Tasks;
using System.Text.Json;
using AbpAdmin.DataScopes;
using AbpAdmin.Grids;
using AbpAdmin.Permissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Security.Claims;
using AbpAdmin.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Localization;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BlobStoring;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Emailing;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

public class UserExportJob(
    IUserExcelBuilder excelBuilder,
    IIdentityUserRepository users,
    EmployeeRegistry registry,
    Microsoft.AspNetCore.Identity.IUserClaimsPrincipalFactory<IdentityUser> principalFactory,
    ICurrentPrincipalAccessor principal,
    IPermissionChecker permissions,
    ICurrentDataScopeProvider scopes,
    ICurrentTenant currentTenant,
    IRepository<UserExcelFile, Guid> files,
    IBlobContainer<UserExportBlobContainer> blobs,
    IEmailSender emailSender,
    IStringLocalizer<AbpAdminResource> localizer,
    ILogger<UserExportJob> logger,
    IGuidGenerator guidGenerator,
    IClock clock) : AsyncBackgroundJob<UserExportJobArgs>, ITransientDependency
{
    public const int MaxExportRows = 50_000;

    [UnitOfWork(isTransactional: false)]
    public override async Task ExecuteAsync(UserExportJobArgs args)
    {
        using (currentTenant.Change(args.TenantId))
        {
            if (await registry.CurrentVersionAsync(args.UserId, args.TenantId) == null) return;
            var user = await users.FindAsync(args.UserId);
            if (user == null || user.TenantId != args.TenantId) return;
            using var identity = principal.Change(await principalFactory.CreateAsync(user));
            if (!await permissions.IsGrantedAsync(IdentityPermissions.Users.Default) ||
                !await permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.Export)) return;
            if (args.AccessDigest == null || args.AccessDigest != await UserExportJobArgs.GetAccessDigestAsync(scopes))
            {
                logger.LogInformation("Employee export cancelled because its original scope is unavailable or changed.");
                return;
            }

            var fields = new EmployeeFields(!args.MaskSensitive, args.IncludeSecurity);
            var current = await EmployeeFields.ReadAsync(permissions);
            if ((fields.Contact && !current.Contact) || (fields.Security && !current.Security)) return;

            var query = args.GridQuery ?? new GridQueryInput { Keyword = args.Filter };
            var asOf = args.StatusAsOf == default ? new DateTimeOffset(clock.Now) : args.StatusAsOf;
            var totalCount = await excelBuilder.CountGridAsync(query, fields, asOf);
            if (totalCount > MaxExportRows)
            {
                logger.LogWarning(
                    "User export matched {TotalCount} rows which exceeds the export cap of {MaxExportRows}; only the first {MaxExportRows} rows will be exported.",
                    totalCount, MaxExportRows, MaxExportRows);
            }

            var content = await excelBuilder.BuildGridAsync(query, MaxExportRows, fields, asOf);
            var fileName = $"users-{clock.Now:yyyyMMdd-HHmmss}.xlsx";
            var excelFileId = guidGenerator.Create();
            var blobName = excelFileId.ToString();

            var excelFile = new UserExcelFile(
                excelFileId,
                fileName,
                args.TenantId,
                args.UserId,
                JsonSerializer.Serialize(content.Access));

            await files.InsertAsync(excelFile, autoSave: true);

            try
            {
                await blobs.SaveAsync(blobName, content.Bytes);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "Saving user export blob {BlobName} failed, compensating by deleting the inserted record {RecordId}.",
                    blobName, excelFileId);
                try
                {
                    await files.DeleteAsync(excelFile, autoSave: true);
                }
                catch (Exception compensateEx)
                {
                    logger.LogWarning(compensateEx,
                        "Compensating delete of user export record {RecordId} also failed; it may need manual cleanup.",
                        excelFileId);
                }

                throw;
            }

            try
            {
                await emailSender.SendAsync(
                    user.Email!,
                    localizer["UserExport:EmailSubject"],
                    localizer["UserExport:EmailBody", fileName]);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "User export succeeded but the notification email failed. File {FileName} is still downloadable from the export list.",
                    fileName);
            }
        }
    }
}
