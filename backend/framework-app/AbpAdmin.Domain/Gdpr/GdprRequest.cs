using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Gdpr;

public class GdprRequest : Entity<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid UserId { get; protected set; }

    public virtual DateTime CreationTime { get; protected set; }

    public virtual DateTime ReadyTime { get; protected set; }

    protected GdprRequest()
    {
    }

    public GdprRequest(Guid id, Guid? tenantId, Guid userId, DateTime creationTime, TimeSpan preparationTime)
        : base(id)
    {
        TenantId = tenantId;
        UserId = userId;
        CreationTime = creationTime;
        ReadyTime = creationTime.Add(preparationTime);
    }
}
