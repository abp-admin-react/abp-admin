using System;
using Volo.Abp.Auditing;

namespace AbpAdmin.DataScopes;

public interface IHasDataScope : IMayHaveCreator
{
    Guid? OrganizationUnitId { get; }
}
