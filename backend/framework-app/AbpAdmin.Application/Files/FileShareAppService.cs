using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AbpAdmin.RateLimiting;
using EasyAbp.FileManagement.Files;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BlobStoring;
using Volo.Abp.Content;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Files;

/// <summary>创建、查询和撤销公开分享均要求文件下载权限，仅有查看权限的用户不能发放匿名下载凭证。</summary>
[Authorize]
public class FileShareAppService : AbpAdminAppService, IFileShareAppService
{
    private readonly IRepository<FileShareLink, Guid> _shareRepository;
    private readonly IFileAppService _fileAppService;
    private readonly IFileRepository _fileRepository;
    private readonly IBlobContainer<AdminFileBlobContainer> _blobContainer;

    public FileShareAppService(
        IRepository<FileShareLink, Guid> shareRepository,
        IFileAppService fileAppService,
        IFileRepository fileRepository,
        IBlobContainer<AdminFileBlobContainer> blobContainer)
    {
        _shareRepository = shareRepository;
        _fileAppService = fileAppService;
        _fileRepository = fileRepository;
        _blobContainer = blobContainer;
    }

    public virtual async Task<FileShareLinkDto> CreateAsync(CreateFileShareLinkInput input)
    {
        await _fileAppService.GetDownloadInfoAsync(input.FileId);

        if (!input.IsPublic)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkInvalid);
        }

        var now = Clock.Now;
        var maxExpire = now.AddDays(FileShareLinkConsts.MaxExpireDays);
        var expire = input.ExpireTime ?? now.AddDays(7);
        if (expire <= now || expire > maxExpire)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkInvalid);
        }

        if (input.MaxDownloads.HasValue && input.MaxDownloads.Value <= 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkInvalid);
        }

        var entity = new FileShareLink(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.FileId,
            CreateToken(),
            expire,
            isPublic: true,
            input.MaxDownloads);

        await _shareRepository.InsertAsync(entity);
        return Map(entity);
    }

    public virtual async Task<ListResultDto<FileShareLinkDto>> GetListAsync(Guid fileId)
    {
        await _fileAppService.GetDownloadInfoAsync(fileId);
        var list = await _shareRepository.GetListAsync(x => x.FileId == fileId);
        return new ListResultDto<FileShareLinkDto>(list.Select(Map).ToList());
    }

    public virtual async Task DeleteAsync(Guid id)
    {
        var share = await _shareRepository.GetAsync(id);
        await _fileAppService.GetDownloadInfoAsync(share.FileId);
        await _shareRepository.DeleteAsync(share);
    }

    /// <summary>匿名下载公开文件。无效、过期或次数用尽的链接统一返回链接失效，避免泄露令牌状态。</summary>
    [AllowAnonymous]
    [RemoteService(false)]
    [OperationRateLimiting(OperationRateLimitingPolicyNames.FileShareDownload)]
    public virtual async Task<IRemoteStreamContent> DownloadByTokenAsync(
        [RateLimitingParameter] string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > FileShareLinkConsts.MaxTokenLength)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkExpired);
        }

        FileShareLink? share;
        using (DataFilter.Disable<IMultiTenant>())
        {
            share = await _shareRepository.FindAsync(x => x.Token == token);
        }

        if (share == null || !share.IsPublic)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkExpired);
        }

        using (CurrentTenant.Change(share.TenantId))
        {
            var file = await _fileRepository.FindAsync(share.FileId);
            if (file is null || string.IsNullOrWhiteSpace(file.BlobName))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkExpired);
            }

            if (!share.TryConsumeDownload(Clock.Now))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkExpired);
            }

            try
            {
                await _shareRepository.UpdateAsync(share, autoSave: true);
            }
            catch (AbpDbConcurrencyException)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkExpired);
            }

            try
            {
                var stream = await _blobContainer.GetAsync(file.BlobName);
                return new RemoteStreamContent(
                    stream,
                    fileName: file.FileName,
                    contentType: string.IsNullOrWhiteSpace(file.MimeType) ? "application/octet-stream" : file.MimeType);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.LogWarning(ex, "Share link {ShareId} blob missing for file {FileId}", share.Id, share.FileId);
                await TryRollbackDownloadAsync(share);
                throw new BusinessException(AbpAdminDomainErrorCodes.Files.ShareLinkExpired);
            }
        }
    }

    private async Task TryRollbackDownloadAsync(FileShareLink share)
    {
        share.RollbackDownload();
        try
        {
            await _shareRepository.UpdateAsync(share, autoSave: true);
        }
        catch (AbpDbConcurrencyException ex)
        {
            Logger.LogWarning(ex, "Share {ShareId} download count rollback skipped due to concurrent update", share.Id);
        }
    }

    private FileShareLinkDto Map(FileShareLink entity)
    {
        return new FileShareLinkDto
        {
            Id = entity.Id,
            FileId = entity.FileId,
            Token = entity.Token,
            ExpireTime = entity.ExpireTime,
            IsPublic = entity.IsPublic,
            DownloadCount = entity.DownloadCount,
            MaxDownloads = entity.MaxDownloads,
            DownloadUrl = $"/api/app/file-share/by-token/{entity.Token}"
        };
    }

    private static string CreateToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
