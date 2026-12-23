using System.ComponentModel;

namespace AbpAdmin.Menus;

[Description("菜单类型")]
public enum MenuTypeEnum
{
    [Description("目录")]
    Catalog = 1,

    [Description("菜单")]
    Menu = 2
}
