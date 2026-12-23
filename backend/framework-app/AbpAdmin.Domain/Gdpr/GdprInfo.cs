using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Gdpr;

public class GdprInfo : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid RequestId { get; protected set; }

    public virtual string Data { get; protected set; } = default!;

    public virtual string Provider { get; protected set; } = default!;

    protected GdprInfo()
    {
    }

    public GdprInfo(Guid id, Guid? tenantId, Guid requestId, string provider, string data)
        : base(id)
    {
        TenantId = tenantId;
        RequestId = requestId;
        Provider = provider;
        Data = data;
    }
}
