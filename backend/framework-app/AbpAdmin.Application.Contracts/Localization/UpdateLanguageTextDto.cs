using System.ComponentModel.DataAnnotations;

namespace AbpAdmin.Localization;

public class UpdateLanguageTextDto
{
    [Required]
    [StringLength(LanguageTextConsts.MaxResourceNameLength)]
    public string ResourceName { get; set; } = string.Empty;

    [Required]
    [StringLength(LanguageTextConsts.MaxCultureNameLength)]
    public string CultureName { get; set; } = string.Empty;

    [Required]
    [StringLength(LanguageTextConsts.MaxNameLength)]
    public string Name { get; set; } = string.Empty;

    /// <summary>本地化文本，空串明确表示未翻译。</summary>
    [Required(AllowEmptyStrings = true)]
    [StringLength(LanguageTextConsts.MaxValueLength)]
    public string Value { get; set; } = string.Empty;
}
