using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Localization;

namespace AbpAdmin.Localization;

public class StaticLocalizationTextProvider : ITransientDependency
{
    private readonly IOptions<AbpLocalizationOptions> _localizationOptions;
    private readonly IStringLocalizerFactory _localizerFactory;

    public StaticLocalizationTextProvider(
        IOptions<AbpLocalizationOptions> localizationOptions,
        IStringLocalizerFactory localizerFactory)
    {
        _localizationOptions = localizationOptions;
        _localizerFactory = localizerFactory;
    }

    private LocalizationResourceBase? GetResourceOrNull(string resourceName)
    {
        return _localizationOptions.Value.Resources.Values
            .FirstOrDefault(x => x.ResourceName == resourceName);
    }

    public virtual async Task<Dictionary<string, string>> GetTextsAsync(
        string resourceName,
        string? cultureName,
        bool includeDefaultCultureFallback = false)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        var resource = GetResourceOrNull(resourceName);
        if (resource == null || string.IsNullOrWhiteSpace(cultureName))
        {
            return result;
        }

        if (resource is not LocalizationResource concreteResource || concreteResource.ResourceType == null)
        {
            return result;
        }

        _localizerFactory.Create(concreteResource.ResourceType);

        var chain = GetCultureFallbackChain(cultureName).ToList();
        if (includeDefaultCultureFallback
            && !string.IsNullOrEmpty(resource.DefaultCultureName)
            && !chain.Contains(resource.DefaultCultureName, StringComparer.Ordinal))
        {
            chain.Insert(0, resource.DefaultCultureName);
        }

        foreach (var culture in chain)
        {
            var dictionary = new Dictionary<string, LocalizedString>(StringComparer.Ordinal);
            await resource.Contributors.FillAsync(culture, dictionary, includeDynamicContributors: false);
            foreach (var (name, value) in dictionary)
            {
                result[name] = value.Value ?? string.Empty;
            }
        }

        return result;
    }

    private static IEnumerable<string> GetCultureFallbackChain(string cultureName)
    {
        var names = new List<string>();
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            var guard = 0;
            while (culture != CultureInfo.InvariantCulture && !string.IsNullOrEmpty(culture.Name) && guard++ < 10)
            {
                names.Add(culture.Name);
                var parent = culture.Parent;
                if (string.IsNullOrEmpty(parent.Name) || parent.Name == culture.Name)
                {
                    break;
                }

                culture = parent;
            }
        }
        catch (CultureNotFoundException)
        {
            return Array.Empty<string>();
        }

        names.Reverse();
        return names;
    }
}
