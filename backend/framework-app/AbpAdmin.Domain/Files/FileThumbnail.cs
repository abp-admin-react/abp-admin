using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Files;

public class FileThumbnail : AuditedEntity<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid FileId { get; protected set; }

    public virtual string? BlobName { get; protected set; }

    public virtual int Width { get; protected set; }

    public virtual int Height { get; protected set; }

    public virtual FileThumbnailStateEnum State { get; protected set; }

    public virtual string? FailureReason { get; protected set; }

    protected FileThumbnail()
    {
    }

    public FileThumbnail(Guid id, Guid? tenantId, Guid fileId)
        : base(id)
    {
        TenantId = tenantId;
        FileId = fileId;
        State = FileThumbnailStateEnum.Pending;
    }

    public virtual void MarkDone(string blobName, int width, int height)
    {
        BlobName = blobName;
        Width = width;
        Height = height;
        State = FileThumbnailStateEnum.Done;
        FailureReason = null;
    }

    public virtual void MarkUnsupported(string? reason)
    {
        State = FileThumbnailStateEnum.Unsupported;
        FailureReason = reason;
    }

    public virtual void MarkFailed(string? reason)
    {
        State = FileThumbnailStateEnum.Failed;
        FailureReason = reason;
    }

    public virtual void ResetToPending()
    {
        State = FileThumbnailStateEnum.Pending;
        FailureReason = null;
    }
}
