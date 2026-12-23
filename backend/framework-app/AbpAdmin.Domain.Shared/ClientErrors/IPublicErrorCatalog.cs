using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

public interface IPublicErrorCatalog
{
    IReadOnlyCollection<PublicErrorDefinition> Definitions { get; }

    PublicErrorDefinition? FindByInternalCode(string internalCode);

    PublicErrorDefinition? FindByPublicCode(string publicCode);
}
