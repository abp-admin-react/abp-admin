using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.DataScopes;

public class RoleDataScope : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual string RoleName { get; protected set; } = default!;

    public virtual DataScopePurposeEnum Purpose { get; protected set; }

    public virtual DataScopeTypeEnum ScopeType { get; protected set; }

    public virtual ICollection<RoleDataScopeOrganizationUnit> CustomOrganizationUnits { get; protected set; } = new List<RoleDataScopeOrganizationUnit>();

    protected RoleDataScope() { }

    public RoleDataScope(Guid id, string roleName, DataScopeTypeEnum scopeType, Guid? tenantId = null,
        DataScopePurposeEnum purpose = DataScopePurposeEnum.Business)
        : base(id)
    {
        RoleName = Check.NotNullOrWhiteSpace(roleName, nameof(roleName), maxLength: RoleDataScopeConsts.MaxRoleNameLength);
        if (!Enum.IsDefined(purpose)) throw new ArgumentOutOfRangeException(nameof(purpose));
        Purpose = purpose;
        SetScopeType(scopeType);
        TenantId = tenantId;
    }

    public void SetScopeType(DataScopeTypeEnum scopeType)
    {
        if (!Enum.IsDefined(scopeType)) throw new ArgumentOutOfRangeException(nameof(scopeType));
        ScopeType = scopeType;
    }

    public void ChangeRoleName(string roleName)
    {
        RoleName = Check.NotNullOrWhiteSpace(roleName, nameof(roleName), maxLength: RoleDataScopeConsts.MaxRoleNameLength);
    }
}
