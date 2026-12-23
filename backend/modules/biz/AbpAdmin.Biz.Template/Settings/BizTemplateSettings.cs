namespace AbpAdmin.Biz.Template.Settings;

/// <summary>设置页按定义枚举，SettingManagement 按名称存储。改名不会迁移已有值，需先迁移旧键，否则原配置会失效。</summary>
public static class BizTemplateSettings
{
    private const string Prefix = "BizTemplate";

    public const string SettingUiGroup = Prefix;

    public static class Project
    {
        public const string MaxProjectsPerUser = Prefix + ".Project.MaxProjectsPerUser";

        public const int DefaultMaxProjectsPerUser = 100;
    }
}
