using System.ComponentModel;

namespace AbpAdmin.DataScopes;

/// <summary>同一角色的业务数据与员工名单独立授权。历史配置归业务。</summary>
[Description("数据范围用途")]
public enum DataScopePurposeEnum
{
    [Description("业务")]
    Business = 0,

    [Description("员工")]
    Employees = 1
}
