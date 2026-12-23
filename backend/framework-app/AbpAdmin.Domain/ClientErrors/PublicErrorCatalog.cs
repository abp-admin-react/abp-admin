using System;
using System.Collections.Generic;
using System.Linq;
using AbpAdmin.ClientErrors;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Domain.ClientErrors;

[ExposeServices(typeof(IPublicErrorCatalog))]
public class PublicErrorCatalog : IPublicErrorCatalog, ISingletonDependency
{
    private readonly IReadOnlyCollection<PublicErrorDefinition> _definitions;

    public PublicErrorCatalog(IEnumerable<IPublicErrorDefinitionProvider> providers)
        : this(Flatten(providers))
    {
    }

    private PublicErrorCatalog(IReadOnlyCollection<PublicErrorDefinition> definitions)
    {
        _definitions = definitions;
    }

    public static PublicErrorCatalog FromDefinitions(IEnumerable<PublicErrorDefinition> definitions)
    {
        if (definitions is null)
        {
            throw new ArgumentNullException(nameof(definitions));
        }

        return new PublicErrorCatalog(definitions.ToList().AsReadOnly());
    }

    private static IReadOnlyCollection<PublicErrorDefinition> Flatten(
        IEnumerable<IPublicErrorDefinitionProvider> providers)
    {
        if (providers is null)
        {
            throw new ArgumentNullException(nameof(providers));
        }

        var flattened = providers
            .SelectMany(p => p.GetDefinitions())
            .ToList();
        PublicErrorCatalogStartupValidator.Validate(flattened);
        return flattened.AsReadOnly();
    }

    public IReadOnlyCollection<PublicErrorDefinition> Definitions => _definitions;

    public PublicErrorDefinition? FindByInternalCode(string internalCode)
    {
        if (string.IsNullOrEmpty(internalCode))
        {
            return null;
        }

        return _definitions.FirstOrDefault(d =>
            string.Equals(d.InternalCode, internalCode, StringComparison.Ordinal));
    }

    public PublicErrorDefinition? FindByPublicCode(string publicCode)
    {
        if (string.IsNullOrEmpty(publicCode))
        {
            return null;
        }

        return _definitions.FirstOrDefault(d =>
            string.Equals(d.PublicCode, publicCode, StringComparison.Ordinal));
    }
}