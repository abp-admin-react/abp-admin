using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using EasyAbp.Abp.DataDictionary;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.DataDictionaries;

/// <summary>按编码读取字典及其展示元数据，登录用户可访问。</summary>
public interface IDataDictionaryViewAppService : IApplicationService
{
    /// <summary>字典分页列表（管理页左列；不含 Items）。按 Code 排序。</summary>
    Task<PagedResultDto<DataDictionaryListItemDto>> QueryAsync(GridQueryInput input);

    Task<PagedResultDto<DataDictionaryListItemDto>> GetListAsync(PagedResultRequestDto input);

    /// <summary>按字典编码取合并视图（模块字典项 join 我们的元数据）。字典不存在时返回 null。</summary>
    Task<DataDictionaryViewDto?> GetAsync(string code);

    /// <summary>创建非静态字典。静态字典只能由代码定义（种子），API 一律创建 IsStatic = false。</summary>
    Task<DataDictionaryViewDto> CreateAsync(CreateDataDictionaryInput input);

    /// <summary>删除字典（静态字典拒绝；非静态字典的展示元数据行一并清理）。</summary>
    Task DeleteAsync(string code);

    /// <summary>全量保存字典和展示元数据，按提交顺序排列。省略的非静态项会被删除，静态字典禁止变更项结构。</summary>
    Task<DataDictionaryViewDto> SaveItemsAsync(string dictionaryCode, SaveDataDictionaryItemsInput input);
}

public class DataDictionaryViewDto
{
    public string Code { get; set; } = default!;

    public string DisplayText { get; set; } = default!;

    public string? Description { get; set; }

    /// <summary>静态字典由代码定义：不允许删除、不允许改编码，只允许改显示名。</summary>
    public bool IsStatic { get; set; }

    public List<DataDictionaryItemViewDto> Items { get; set; } = new();
}

public class DataDictionaryItemViewDto
{
    public string Code { get; set; } = default!;

    public string DisplayText { get; set; } = default!;

    public string? Description { get; set; }

    /// <summary>模块 DTO 不带这个字段，但实体上有——静态项在管理页禁止删除、禁止改编码。</summary>
    public bool IsStatic { get; set; }

    /// <summary>antd 标签色标识（DataDictionaryTagTypes），来自 AppDataDictionaryItemMetas。</summary>
    public string? TagType { get; set; }

    /// <summary>显示顺序（枚举字典 = 成员声明顺序）。不要按 Code 排序：数值字符串序下 "10" 排在 "2" 前。</summary>
    public int Order { get; set; }
}

/// <summary>字典列表项（管理页左列；不含 Items）。</summary>
public class DataDictionaryListItemDto
{
    public Guid Id { get; set; }

    public string Code { get; set; } = default!;

    public string DisplayText { get; set; } = default!;

    public string? Description { get; set; }

    /// <summary>静态字典由代码定义：不允许删除、不允许改编码，只允许改显示名。</summary>
    public bool IsStatic { get; set; }
}

/// <summary>创建字典。IsStatic 不开放：静态字典只能由代码定义（种子），API 一律创建非静态字典。</summary>
public class CreateDataDictionaryInput
{
    /// <summary>字典编码。代码与前端消费字典的键，创建后不可改。</summary>
    [Required]
    [StringLength(DataDictionaryConsts.MaxCodeLength)]
    public string Code { get; set; } = default!;

    [Required]
    [StringLength(DataDictionaryConsts.MaxDisplayTextLength)]
    public string DisplayText { get; set; } = default!;

    [StringLength(DataDictionaryConsts.MaxDescriptionLength)]
    public string? Description { get; set; }
}

/// <summary>原子保存字典项的单个条目（SaveItemsAsync 用）。Order 由数组顺序决定，不单独传。</summary>
public class SaveDataDictionaryItemInput
{
    /// <summary>字典项编码；静态项编码不可改（服务端按编码集合校验）。</summary>
    [Required]
    [StringLength(DataDictionaryItemConsts.MaxCodeLength)]
    public string Code { get; set; } = default!;

    [Required]
    [StringLength(DataDictionaryConsts.MaxDisplayTextLength)]
    public string DisplayText { get; set; } = default!;

    [StringLength(DataDictionaryConsts.MaxDescriptionLength)]
    public string? Description { get; set; }

    /// <summary>antd 标签色标识，可选值见 DataDictionaryTagTypes；null 表示无颜色。</summary>
    [StringLength(DataDictionaryItemMetaConsts.MaxTagTypeLength)]
    public string? TagType { get; set; }
}

/// <summary>字典项全量替换请求。省略的非静态项会被删除，静态项只能修改文本及展示信息。</summary>
public class SaveDataDictionaryItemsInput : IValidatableObject
{
    public const int MaxItemCount = 500;

    [Required]
    [StringLength(DataDictionaryConsts.MaxDisplayTextLength)]
    public string DisplayText { get; set; } = default!;

    [StringLength(DataDictionaryConsts.MaxDescriptionLength)]
    public string? Description { get; set; }

    [Required]
    public List<SaveDataDictionaryItemInput> Items { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Items.Count > MaxItemCount)
        {
            yield return new ValidationResult(
                $"字典项数量不能超过 {MaxItemCount}（当前 {Items.Count}）。",
                new[] { nameof(Items) });
        }
    }
}
