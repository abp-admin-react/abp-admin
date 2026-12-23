using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;

namespace AbpAdmin.DataScopes;

public sealed class DataScopeSnapshot
{
    public bool IsAll { get; }

    public bool SelfOnly { get; }

    public IReadOnlyCollection<Guid> OrganizationUnitIds { get; }

    public Guid? UserId { get; }

    public DataScopeSnapshot(bool isAll, bool selfOnly, IReadOnlyCollection<Guid> organizationUnitIds, Guid? userId)
    {
        IsAll = isAll;
        SelfOnly = selfOnly;
        OrganizationUnitIds = organizationUnitIds ?? Array.Empty<Guid>();
        UserId = userId;
    }

    public void EnsureCanGrant(DataScopeTypeEnum type, IEnumerable<Guid> customIds)
    {
        if (IsAll || type == DataScopeTypeEnum.SelfOnly) return;
        if (type != DataScopeTypeEnum.Custom)
            throw new BusinessException(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation)
                .WithData("ScopeType", type);

        var outsideCount = customIds.Except(OrganizationUnitIds).Count();
        if (outsideCount > 0)
            throw new BusinessException(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeCustomOuOutOfScope)
                .WithData("Count", outsideCount);
    }
}
