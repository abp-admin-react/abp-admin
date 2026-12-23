using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace AbpAdmin.DataScopes;

public class CreateUpdateRoleDataScopeDto
{
    [Required]
    [StringLength(RoleDataScopeConsts.MaxRoleNameLength)]
    public string RoleName { get; set; } = default!;

    [EnumDataType(typeof(DataScopePurposeEnum))]
    public DataScopePurposeEnum Purpose { get; set; } = DataScopePurposeEnum.Business;

    [System.Text.Json.Serialization.JsonRequired]
    [EnumDataType(typeof(DataScopeTypeEnum))]
    public DataScopeTypeEnum ScopeType { get; set; }

    /// <summary>
    /// 自定义组织单元集合（<see cref="DataScopeTypeEnum.Custom"/> 时必填）。
    /// </summary>
    [Required]
    public List<Guid> CustomOrganizationUnitIds { get; set; } = new();
}
