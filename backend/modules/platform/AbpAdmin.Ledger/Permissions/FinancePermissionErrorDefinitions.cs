using System.Collections.Generic;
using AbpAdmin.ClientErrors;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Ledger.Permissions;

[ExposeServices(typeof(IPublicErrorDefinitionProvider))]
public sealed class FinancePermissionErrorDefinitions : IPublicErrorDefinitionProvider, ISingletonDependency
{
    public IEnumerable<PublicErrorDefinition> GetDefinitions() =>
    [
        new()
        {
            InternalCode = FinanceErrorCodes.AdjustSelfApproveNotAllowed,
            PublicCode = ClientErrorCodes.Forbidden,
            Kind = PublicErrorKind.Forbidden,
            ResourceType = typeof(ClientErrorResource),
            MessageKey = "Forbidden"
        }
    ];
}
