using System.ComponentModel;

namespace AbpAdmin.DataScopes;

[Description("数据范围类型")]
public enum DataScopeTypeEnum
{
    [Description("全部数据")]
    All = 0,

    [Description("当前组织单元及子级")]
    CurrentOuAndChildren = 1,

    [Description("仅当前组织单元")]
    CurrentOu = 2,

    [Description("自定义组织单元")]
    Custom = 3,

    [Description("仅本人数据")]
    SelfOnly = 4
}
