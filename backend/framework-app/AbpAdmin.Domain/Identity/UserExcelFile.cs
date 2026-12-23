using System;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Identity;

public class UserExcelFile : CreationAuditedEntity<Guid>, IMultiTenant
{
    public static int MaxFileNameLength { get; set; } = 256;

    public virtual Guid? TenantId { get; protected set; }

    public virtual string FileName { get; protected set; } = default!;

    /// <summary>生成文件时的字段授权和实际员工 ID。旧文件缺少这项记录，不能验证当前访问权。</summary>
    [DisableAuditing]
    public virtual string? AccessSnapshot { get; protected set; }

    protected UserExcelFile()
    {
    }

    public UserExcelFile(
        Guid id,
        string fileName,
        Guid? tenantId = null,
        Guid? creatorId = null,
        string? accessSnapshot = null)
        : base(id)
    {
        FileName = Check.NotNullOrWhiteSpace(fileName, nameof(fileName), MaxFileNameLength);
        TenantId = tenantId;
        CreatorId = creatorId;
        AccessSnapshot = accessSnapshot;
    }
}
