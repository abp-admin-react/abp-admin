using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;

namespace AbpAdmin.Localization;

/// <summary>可按 ResourceName、Name、Value、BaseValue 排序。多个字段用逗号分隔，可指定 asc 或 desc。无有效字段时按资源名和名称排序。</summary>
public class GetLanguageTextsInput : PagedAndSortedResultRequestDto
{
    /// <summary>
    /// 资源名，可选：不传 = 跨全部注册资源列出（Pro 同款；表格以 ResourceName 列区分来源）。
    /// </summary>
    [StringLength(LanguageTextConsts.MaxResourceNameLength)]
    public string? ResourceName { get; set; }

    /// <summary>目标文化，必填。</summary>
    [Required]
    [StringLength(LanguageTextConsts.MaxCultureNameLength)]
    public string CultureName { get; set; } = string.Empty;

    /// <summary>
    /// 基准文化对照（BaseValue 列），可选；含父文化回退，不传则 BaseValue 为 null。
    /// </summary>
    [StringLength(LanguageTextConsts.MaxCultureNameLength)]
    public string? BaseCultureName { get; set; }

    /// <summary>模糊过滤：匹配 key 或生效值（不区分大小写）。</summary>
    public string? Filter { get; set; }

    /// <summary>true = 只看未翻译（生效值为空的行，含从未覆盖的静态 key）。</summary>
    public bool OnlyEmpty { get; set; }
}
