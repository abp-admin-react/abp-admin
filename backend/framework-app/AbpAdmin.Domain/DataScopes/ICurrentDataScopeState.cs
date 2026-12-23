using System;
using System.Collections.Generic;

namespace AbpAdmin.DataScopes;

public interface ICurrentDataScopeState
{
    bool IsAll { get; }

    bool SelfOnly { get; }

    Guid? UserId { get; }

    IReadOnlyCollection<Guid> OrganizationUnitIds { get; }

    IDisposable Change(DataScopeSnapshot? snapshot);
}
