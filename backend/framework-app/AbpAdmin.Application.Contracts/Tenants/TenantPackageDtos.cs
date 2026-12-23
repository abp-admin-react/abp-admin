using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Volo.Abp.Application.Dtos;

namespace AbpAdmin.Tenants;

public class TenantPackageDto : EntityDto<Guid>
{
    public string Name { get; set; } = default!;

    public string? Remark { get; set; }

    public int MenuCount { get; set; }
}

public class TenantPackageCreateDto
{
    [Required]
    [StringLength(TenantPackageConsts.MaxNameLength)]
    public string Name { get; set; } = default!;

    [StringLength(TenantPackageConsts.MaxRemarkLength)]
    public string? Remark { get; set; }
}

public class TenantPackageUpdateDto : TenantPackageCreateDto
{
}

public class TenantPackageListInput : PagedAndSortedResultRequestDto
{
    public string? Filter { get; set; }
}

public class TenantPackageMenuSelectionDto
{
    /// <summary>Host 模板树（管理端全量，含停用/隐藏），结构同菜单管理的 MenuTreeDto。</summary>
    public List<Menus.MenuTreeDto> Tree { get; set; } = new();

    /// <summary>已勾选的模板菜单 Id。</summary>
    public List<Guid> CheckedMenuIds { get; set; } = new();
}

public class UpdateTenantPackageMenusDto
{
    public List<Guid> MenuIds { get; set; } = new();
}

/// <summary>必须主动选择来源。显式 null 表示全量，缺少字段时拒绝重置。</summary>
public class PreviewTenantPackageDto
{
    [JsonRequired]
    public Guid? PackageId { get; set; }
}

/// <summary>重置只能使用与预览一致的来源和菜单版本。</summary>
public sealed class ApplyTenantPackageDto : PreviewTenantPackageDto
{
    [Required]
    public string PreviewStamp { get; set; } = string.Empty;
}

public class TenantPackagePreviewDto
{
    public string PreviewStamp { get; set; } = string.Empty;

    public List<string> Added { get; set; } = new();

    public List<string> Removed { get; set; } = new();
}
