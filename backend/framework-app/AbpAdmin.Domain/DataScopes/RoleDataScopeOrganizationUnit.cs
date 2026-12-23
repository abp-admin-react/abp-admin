using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.DataScopes;

public class RoleDataScopeOrganizationUnit : Entity
{
    public virtual Guid RoleDataScopeId { get; protected set; }

    public virtual Guid OrganizationUnitId { get; protected set; }

    protected RoleDataScopeOrganizationUnit() { }

    public RoleDataScopeOrganizationUnit(Guid roleDataScopeId, Guid organizationUnitId)
    {
        RoleDataScopeId = roleDataScopeId;
        OrganizationUnitId = organizationUnitId;
    }

    public override object[] GetKeys()
    {
        return new object[] { RoleDataScopeId, OrganizationUnitId };
    }
}
