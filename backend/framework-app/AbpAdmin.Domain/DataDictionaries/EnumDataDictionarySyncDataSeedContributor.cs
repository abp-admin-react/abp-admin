using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EasyAbp.Abp.DataDictionary;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace AbpAdmin.DataDictionaries;

public class EnumDataDictionarySyncDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private static readonly string[] ScannedAssemblyNames =
    [
        "AbpAdmin.Domain.Shared",
        "AbpAdmin.Application.Contracts"
    ];

    private readonly IDataDictionaryRepository _dataDictionaryRepository;
    private readonly IDataDictionaryManager _dataDictionaryManager;
    private readonly IRepository<DataDictionaryItemMeta, Guid> _metaRepository;
    private readonly DataDictionaryItemMetaManager _metaManager;

    public ILogger<EnumDataDictionarySyncDataSeedContributor> Logger { get; set; }

    public EnumDataDictionarySyncDataSeedContributor(
        IDataDictionaryRepository dataDictionaryRepository,
        IDataDictionaryManager dataDictionaryManager,
        IRepository<DataDictionaryItemMeta, Guid> metaRepository,
        DataDictionaryItemMetaManager metaManager)
    {
        _dataDictionaryRepository = dataDictionaryRepository;
        _dataDictionaryManager = dataDictionaryManager;
        _metaRepository = metaRepository;
        _metaManager = metaManager;
        Logger = NullLogger<EnumDataDictionarySyncDataSeedContributor>.Instance;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        var plans = EnumDictionarySyncPlanBuilder.BuildPlans(
            GetCandidateTypes(), message => Logger.LogWarning("{Message}", message));

        if (plans.Count == 0)
        {
            Logger.LogWarning("枚举同步没有扫到任何以 {Suffix} 结尾的公开枚举，请检查扫描范围。", EnumDictionarySyncPlanBuilder.EnumTypeSuffix);
        }

        var dictionaries = await _dataDictionaryRepository.GetListAsync(includeDetails: true);

        dictionaries = await RemoveDroppedEnumDictionariesAsync(dictionaries, plans);
        await ApplyPlansAsync(dictionaries, plans, context.TenantId);
        var orphanCount = await RemoveOrphanMetasAsync(dictionaries);

        Logger.LogInformation("枚举字典同步完成：{Count} 个枚举字典，清理孤儿元数据 {OrphanCount} 行。", plans.Count, orphanCount);
    }

    private async Task<List<DataDictionary>> RemoveDroppedEnumDictionariesAsync(
        List<DataDictionary> dictionaries, List<EnumDictionarySyncPlan> plans)
    {
        var planCodes = plans.Select(p => p.DictionaryCode).ToHashSet();
        var handWrittenCodes = AbpAdminDictionaryCodes.All.ToHashSet();

        foreach (var dict in dictionaries
                     .Where(d => d.IsStatic && !handWrittenCodes.Contains(d.Code) && !planCodes.Contains(d.Code))
                     .ToList())
        {
            Logger.LogInformation("字典 {Code} 是静态字典但既非手写种子也无对应枚举，删除（对应枚举类型已从代码移除）。", dict.Code);
            await _dataDictionaryRepository.DeleteAsync(dict);
            dictionaries.Remove(dict);
        }

        return dictionaries;
    }

    private async Task ApplyPlansAsync(
        List<DataDictionary> dictionaries, List<EnumDictionarySyncPlan> plans, Guid? tenantId)
    {
        foreach (var plan in plans)
        {
            var dict = dictionaries.FirstOrDefault(d => d.Code == plan.DictionaryCode);
            var isNew = dict == null;
            var itemCodesBefore = dict?.Items.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);

            if (isNew)
            {
                dict = new DataDictionary(
                    EnumDictionarySyncPlanBuilder.CreateStableDictionaryId(tenantId, plan.EnumType.FullName!),
                    tenantId,
                    plan.DictionaryCode,
                    plan.DictionaryDisplayText,
                    plan.EnumType.FullName!,
                    new List<DataDictionaryItem>(),
                    isStatic: true);
            }

            foreach (var item in plan.Items)
            {
                if (dict!.Items.All(x => x.Code != item.Code))
                {
                    dict.Items.Add(new DataDictionaryItem(
                        dict.Id, tenantId, item.Code, item.DisplayText, item.Description, isStatic: true));
                }

                await _metaManager.UpsertIfMissingAsync(plan.DictionaryCode, item.Code, item.TagType, item.Order);
            }

            var currentCodes = plan.Items.Select(x => x.Code).ToHashSet();
            dict!.Items.RemoveAll(x => !currentCodes.Contains(x.Code));

            if (isNew)
            {
                await _dataDictionaryManager.CreateAsync(dict);
                dictionaries.Add(dict);
            }
            else if (!itemCodesBefore!.SetEquals(dict!.Items.Select(x => x.Code)))
            {
                await _dataDictionaryManager.UpdateAsync(dict);
            }
        }
    }

    private async Task<int> RemoveOrphanMetasAsync(List<DataDictionary> dictionaries)
    {
        var keep = dictionaries
            .SelectMany(d => d.Items.Select(i => (DictionaryCode: d.Code, ItemCode: i.Code)))
            .ToHashSet();
        var allMetas = await _metaRepository.GetListAsync();
        var orphans = allMetas
            .Where(m => !keep.Contains((m.DictionaryCode, m.ItemCode)))
            .ToList();
        if (orphans.Count > 0)
        {
            await _metaRepository.DeleteManyAsync(orphans);
        }

        return orphans.Count;
    }

    private IEnumerable<Type> GetCandidateTypes()
    {
        foreach (var assemblyName in ScannedAssemblyNames)
        {
            Assembly? assembly = null;
            try
            {
                assembly = Assembly.Load(new AssemblyName(assemblyName));
            }
            catch (Exception exception)
            {
                Logger.LogWarning(exception,
                    "枚举字典同步按名加载程序集 {AssemblyName} 失败，该程序集的枚举本轮不会同步。", assemblyName);
            }

            if (assembly == null)
            {
                continue;
            }

            foreach (var type in assembly.GetTypes())
            {
                yield return type;
            }
        }
    }
}
