using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

public interface IPublicErrorDefinitionProvider
{
    IEnumerable<PublicErrorDefinition> GetDefinitions();
}
