using System;
using Volo.Abp.Application.Dtos;

namespace AbpAdmin.Localization;

/// <summary>静态文本与覆盖文本的合并结果。没有数据库记录的静态文本不含记录 ID。</summary>
public class LanguageTextDto : EntityDto
{
    /// <summary>覆盖行的实体 Id；静态基线行（无覆盖）为 null。</summary>
    public Guid? Id { get; set; }

    /// <summary>ABP 资源名。客户静态资源在列表里 IsReadOnly=true。</summary>
    public string ResourceName { get; set; } = string.Empty;

    /// <summary>目标文化名，如 zh-Hans。</summary>
    public string CultureName { get; set; } = string.Empty;

    /// <summary>资源内的本地化 key。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>目标文化的生效值，依次使用本层覆盖、宿主覆盖和静态文本。可回退到父文化，不回退到默认文化，以便识别漏译。</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>基准文化的生效值，可回退到父文化和资源默认文化。未指定基准文化或未找到对应文本时为空。</summary>
    public string? BaseValue { get; set; }

    /// <summary>当前宿主或租户是否有可恢复的覆盖。租户继承的宿主覆盖不计入。</summary>
    public bool IsOverridden { get; set; }

    /// <summary>
    /// 客户静态资源不可在线覆盖。列表标明只读；UpdateAsync 仍会拒绝写入。
    /// </summary>
    public bool IsReadOnly { get; set; }
}
