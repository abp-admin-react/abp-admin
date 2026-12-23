using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.DataScopes;

public class FrameworkDataScopeRecord : AuditedAggregateRoot<Guid>, IHasDataScope, IMultiTenant
{
    public Guid? TenantId { get; protected set; }
    public Guid? OrganizationUnitId { get; protected set; }
    public string Name { get; protected set; } = string.Empty;

    protected FrameworkDataScopeRecord() { }

    public FrameworkDataScopeRecord(Guid id, string name, Guid? organizationUnitId = null) : base(id)
    {
        Name = name;
        OrganizationUnitId = organizationUnitId;
    }
}
