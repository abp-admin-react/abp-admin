using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using EasyAbp.Abp.DataDictionary;
using Volo.Abp;

namespace AbpAdmin.DataDictionaries;

public class EnumDictionarySyncItemPlan
{
    public string Code { get; set; } = default!;

    public string DisplayText { get; set; } = default!;

    public string Description { get; set; } = default!;

    public string? TagType { get; set; }

    public int Order { get; set; }
}

public class EnumDictionarySyncPlan
{
    public Type EnumType { get; set; } = default!;

    public string DictionaryCode { get; set; } = default!;

    public string DictionaryDisplayText { get; set; } = default!;

    public List<EnumDictionarySyncItemPlan> Items { get; set; } = new();
}

public static class EnumDictionarySyncPlanBuilder
{
    public const string EnumTypeSuffix = "Enum";

    public static List<EnumDictionarySyncPlan> BuildPlans(
        IEnumerable<Type> candidateTypes,
        Action<string> logWarning)
    {
        var plans = new List<EnumDictionarySyncPlan>();

        foreach (var type in candidateTypes
                     .Where(t => t.IsEnum && t.IsPublic)
                     .OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            if (!type.Name.EndsWith(EnumTypeSuffix, StringComparison.Ordinal))
            {
                logWarning($"公开枚举 {type.FullName} 不以 {EnumTypeSuffix} 结尾，跳过字典同步。若它应该进字典，请把类型名加上 {EnumTypeSuffix} 后缀。");
                continue;
            }

            var dictionaryCode = type.Name[..^EnumTypeSuffix.Length];
            var plan = new EnumDictionarySyncPlan
            {
                EnumType = type,
                DictionaryCode = dictionaryCode,
                DictionaryDisplayText = type.GetCustomAttribute<DescriptionAttribute>()?.Description
                                        ?? dictionaryCode
            };

            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Static);
            var order = 0;
            foreach (var field in fields)
            {
                var memberName = field.Name;
                var code = Convert.ToInt64(field.GetRawConstantValue(), CultureInfo.InvariantCulture)
                    .ToString(CultureInfo.InvariantCulture);

                var displayText = field.GetCustomAttribute<DescriptionAttribute>()?.Description;
                if (displayText.IsNullOrWhiteSpace())
                {
                    logWarning($"枚举成员 {type.FullName}.{memberName} 没有 [Description]，字典显示名回落为成员名。");
                    displayText = memberName;
                }

                if (displayText.Length > DataDictionaryItemConsts.MaxDisplayTextLength)
                {
                    logWarning($"枚举成员 {type.FullName}.{memberName} 的 [Description] 超过 {DataDictionaryItemConsts.MaxDisplayTextLength} 字符，已截断。");
                    displayText = displayText[..DataDictionaryItemConsts.MaxDisplayTextLength];
                }

                var tagType = field.GetCustomAttribute<DictionaryTagAttribute>()?.TagType;
                if (!DataDictionaryTagTypes.IsValid(tagType))
                {
                    logWarning($"枚举成员 {type.FullName}.{memberName} 的 [DictionaryTag] 取值 \"{tagType}\" 不在 DataDictionaryTagTypes 内，已忽略。");
                    tagType = null;
                }

                plan.Items.Add(new EnumDictionarySyncItemPlan
                {
                    Code = code,
                    DisplayText = displayText,
                    Description = memberName,
                    TagType = tagType,
                    Order = order++
                });
            }

            plans.Add(plan);
        }

        var duplicate = plans.GroupBy(p => p.DictionaryCode).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
        {
            throw new AbpException(
                $"枚举同步到数据字典时发现字典编码冲突：{duplicate.Key} " +
                $"（{string.Join(", ", duplicate.Select(p => p.EnumType.FullName))}）。请重命名其中一个枚举类型。");
        }

        return plans;
    }

    public static Guid CreateStableDictionaryId(Guid? tenantId, string enumTypeFullName)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(
            $"{enumTypeFullName}@{(tenantId?.ToString("N") ?? "host")}"));
        return new Guid(bytes);
    }
}
