using System;
using AbpAdmin.DataScopes;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Biz.Template.Entities;

public class BizDataScopeDemo : AuditedAggregateRoot<Guid>, IHasDataScope, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid? OrganizationUnitId { get; protected set; }

    public virtual string Name { get; protected set; } = default!;

    protected BizDataScopeDemo()
    {
    }

    public BizDataScopeDemo(Guid id, string name, Guid? organizationUnitId = null)
        : base(id)
    {
        Name = Check.NotNullOrWhiteSpace(name, nameof(name), maxLength: 128);
        OrganizationUnitId = organizationUnitId;
    }
}
