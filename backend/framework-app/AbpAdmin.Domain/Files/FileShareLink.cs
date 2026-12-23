using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Files;

public class FileShareLink : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid FileId { get; protected set; }

    public virtual string Token { get; protected set; } = default!;

    public virtual DateTime ExpireTime { get; protected set; }

    public virtual bool IsPublic { get; protected set; }

    public virtual int DownloadCount { get; protected set; }

    public virtual int? MaxDownloads { get; protected set; }

    protected FileShareLink()
    {
    }

    public FileShareLink(
        Guid id,
        Guid? tenantId,
        Guid fileId,
        string token,
        DateTime expireTime,
        bool isPublic,
        int? maxDownloads)
        : base(id)
    {
        TenantId = tenantId;
        FileId = fileId;
        Token = Check.NotNullOrWhiteSpace(token, nameof(token), FileShareLinkConsts.MaxTokenLength);
        ExpireTime = expireTime;
        IsPublic = isPublic;
        if (maxDownloads.HasValue && maxDownloads.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDownloads), "MaxDownloads must be null or a positive integer.");
        }

        MaxDownloads = maxDownloads;
    }

    public virtual bool IsUsable(DateTime now)
    {
        if (now >= ExpireTime)
        {
            return false;
        }

        if (MaxDownloads.HasValue && DownloadCount >= MaxDownloads.Value)
        {
            return false;
        }

        return true;
    }

    public virtual bool TryConsumeDownload(DateTime now)
    {
        if (!IsUsable(now))
        {
            return false;
        }

        DownloadCount++;
        return true;
    }

    public virtual void RollbackDownload()
    {
        if (DownloadCount > 0)
        {
            DownloadCount--;
        }
    }
}
