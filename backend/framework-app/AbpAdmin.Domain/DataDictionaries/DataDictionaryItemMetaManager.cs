using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace AbpAdmin.DataDictionaries;

public sealed record DataDictionaryItemMetaSaveItem(string ItemCode, string? TagType, int Order);

public class DataDictionaryItemMetaManager : DomainService
{
    private readonly IRepository<DataDictionaryItemMeta, Guid> _metaRepository;

    public DataDictionaryItemMetaManager(IRepository<DataDictionaryItemMeta, Guid> metaRepository)
    {
        _metaRepository = metaRepository;
    }

    public virtual async Task UpsertIfMissingAsync(string dictionaryCode, string itemCode, string? tagType, int order)
    {
        var meta = await FindAsync(dictionaryCode, itemCode);
        if (meta == null)
        {
            await InsertAsync(dictionaryCode, itemCode, tagType, order);
        }
    }

    public virtual async Task<int> DeleteAllForDictionaryAsync(string dictionaryCode)
    {
        var metas = await _metaRepository.GetListAsync(x => x.DictionaryCode == dictionaryCode);
        foreach (var meta in metas)
        {
            await _metaRepository.DeleteAsync(meta);
        }

        return metas.Count;
    }

    public virtual async Task SaveForDictionaryAsync(
        string dictionaryCode,
        IReadOnlyList<DataDictionaryItemMetaSaveItem> items,
        IEnumerable<string> keepItemCodes)
    {
        var metas = await _metaRepository.GetListAsync(x => x.DictionaryCode == dictionaryCode);
        var metaByItemCode = metas.ToDictionary(x => x.ItemCode, StringComparer.Ordinal);
        var keep = keepItemCodes.ToHashSet(StringComparer.Ordinal);

        foreach (var item in items)
        {
            if (metaByItemCode.TryGetValue(item.ItemCode, out var meta))
            {
                meta.Update(item.TagType, item.Order);
            }
            else
            {
                await InsertAsync(dictionaryCode, item.ItemCode, item.TagType, item.Order);
            }
        }

        foreach (var orphan in metas.Where(m => !keep.Contains(m.ItemCode)))
        {
            await _metaRepository.DeleteAsync(orphan);
        }
    }

    private Task<DataDictionaryItemMeta?> FindAsync(string dictionaryCode, string itemCode)
    {
        return _metaRepository.FindAsync(x =>
            x.DictionaryCode == dictionaryCode && x.ItemCode == itemCode);
    }

    private async Task InsertAsync(string dictionaryCode, string itemCode, string? tagType, int order)
    {
        await _metaRepository.InsertAsync(new DataDictionaryItemMeta(
            GuidGenerator.Create(), CurrentTenant.Id, dictionaryCode, itemCode, tagType, order));
    }
}
