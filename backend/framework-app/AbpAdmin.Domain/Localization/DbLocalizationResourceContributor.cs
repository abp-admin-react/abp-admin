using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Localization;

public class DbLocalizationResourceContributor : ILocalizationResourceContributor
{
    private readonly DbExternalLocalizationStore _store;
    private readonly ICurrentTenant _currentTenant;
    private string _resourceName = string.Empty;

    public bool IsDynamic => true;

    public DbLocalizationResourceContributor(
        IServiceProvider rootServiceProvider,
        ICurrentTenant currentTenant)
    {
        _store = rootServiceProvider.GetRequiredService<DbExternalLocalizationStore>();
        _currentTenant = currentTenant;
    }

    public void Initialize(LocalizationResourceInitializationContext context)
    {
        _resourceName = context.Resource.ResourceName;
    }

    public LocalizedString? GetOrNull(string cultureName, string name)
    {
        var dbTexts = _store.GetTextsAsync(_currentTenant.Id, _resourceName, cultureName).GetAwaiter().GetResult();
        if (dbTexts.TryGetValue(name, out var value))
        {
            return new LocalizedString(name, value);
        }
        return null;
    }

    public void Fill(string cultureName, Dictionary<string, LocalizedString> dictionary)
    {
        var dbTexts = _store.GetTextsAsync(_currentTenant.Id, _resourceName, cultureName).GetAwaiter().GetResult();
        foreach (var kvp in dbTexts)
        {
            dictionary[kvp.Key] = new LocalizedString(kvp.Key, kvp.Value);
        }
    }

    public async Task FillAsync(string cultureName, Dictionary<string, LocalizedString> dictionary)
    {
        var dbTexts = await _store.GetTextsAsync(_currentTenant.Id, _resourceName, cultureName);
        foreach (var kvp in dbTexts)
        {
            dictionary[kvp.Key] = new LocalizedString(kvp.Key, kvp.Value);
        }
    }

    public Task<IEnumerable<string>> GetSupportedCulturesAsync() =>
        Task.FromResult<IEnumerable<string>>(new List<string>());
}
