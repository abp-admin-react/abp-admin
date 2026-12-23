using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Notifications;
using EasyAbp.Abp.DataDictionary;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Uow;

namespace AbpAdmin.DataDictionaries;

public class DataDictionaryDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly IDataDictionaryRepository _dataDictionaryRepository;
    private readonly IDataDictionaryManager _dataDictionaryManager;
    private readonly DataDictionaryItemMetaManager _metaManager;
    private readonly IGuidGenerator _guidGenerator;

    public DataDictionaryDataSeedContributor(
        IDataDictionaryRepository dataDictionaryRepository,
        IDataDictionaryManager dataDictionaryManager,
        DataDictionaryItemMetaManager metaManager,
        IGuidGenerator guidGenerator)
    {
        _dataDictionaryRepository = dataDictionaryRepository;
        _dataDictionaryManager = dataDictionaryManager;
        _metaManager = metaManager;
        _guidGenerator = guidGenerator;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        foreach (var def in Definitions)
        {
            var dict = await _dataDictionaryRepository.FindAsync(d => d.Code == def.Code);
            var existingItemCodes = dict?.Items.Select(x => x.Code).ToHashSet() ?? new HashSet<string>();

            if (dict == null)
            {
                dict = new DataDictionary(
                    _guidGenerator.Create(),
                    context.TenantId,
                    def.Code,
                    def.DisplayText,
                    def.Description,
                    new List<DataDictionaryItem>(),
                    isStatic: true);
                foreach (var item in def.Items)
                {
                    dict.AddOrUpdateItem(item.Code, item.DisplayText, item.Description, isStatic: true);
                }
                await _dataDictionaryManager.CreateAsync(dict);
            }
            else
            {
                foreach (var item in def.Items)
                {
                    if (dict.Items.All(x => x.Code != item.Code))
                    {
                        dict.AddOrUpdateItem(item.Code, item.DisplayText, item.Description, isStatic: true);
                    }
                }

                if (dict.Items.Count != existingItemCodes.Count)
                {
                    await _dataDictionaryManager.UpdateAsync(dict);
                }
            }

            var order = 0;
            foreach (var item in def.Items)
            {
                await _metaManager.UpsertIfMissingAsync(def.Code, item.Code, item.TagType, order++);
            }
        }
    }

    private sealed record ItemDef(string Code, string DisplayText, string? Description = null, string? TagType = null);

    private sealed record DictionaryDef(string Code, string DisplayText, string? Description, ItemDef[] Items);

    private static readonly DictionaryDef[] Definitions =
    [
        new(AbpAdminDictionaryCodes.Gender, "性别", "纯配置字典（T3.4 手写种子）",
        [
            new("Unknown", "未知"),
            new("Male", "男"),
            new("Female", "女")
        ]),

        new(AbpAdminDictionaryCodes.EnabledStatus, "启用状态", "纯配置字典（T3.4 手写种子）",
        [
            new(AbpAdminDictionaryCodes.EnabledStatusItems.Enabled, "启用", TagType: DataDictionaryTagTypes.Success),
            new(AbpAdminDictionaryCodes.EnabledStatusItems.Disabled, "停用", TagType: DataDictionaryTagTypes.Error)
        ]),

        new(AbpAdminDictionaryCodes.NotificationMethod, "通知渠道", "翻译表（对齐 T3.5 渠道标识，值集合由后端渠道实现决定）",
        [
            new(NotificationMethodConsts.Mailing, "邮件"),
            new(NotificationMethodConsts.Sms, "短信"),
            new(NotificationMethodConsts.InApp, "站内信")
        ]),

        new(AbpAdminDictionaryCodes.AuditLogHttpMethod, "审计日志 HTTP 方法", "翻译表（审计日志筛选）",
        [
            new("GET", "GET"),
            new("POST", "POST"),
            new("PUT", "PUT"),
            new("DELETE", "DELETE"),
            new("PATCH", "PATCH")
        ]),

        new(AbpAdminDictionaryCodes.ScheduledJobResult, "定时作业执行结果", "翻译表（对齐 T3.3 执行结果）",
        [
            new("true", "成功", TagType: DataDictionaryTagTypes.Success),
            new("false", "失败", TagType: DataDictionaryTagTypes.Error)
        ]),

        new(AbpAdminDictionaryCodes.GdprRequestState, "GDPR 请求状态", "翻译表（T2.4 由 ReadyTime 推导）",
        [
            new("Pending", "准备中", TagType: DataDictionaryTagTypes.Processing),
            new("Ready", "已就绪", TagType: DataDictionaryTagTypes.Success)
        ])
    ];
}
