namespace AbpAdmin.Biz.Template.Permissions;

public static class BizTemplatePermissions
{
    public const string GroupName = "BizTemplate";

    public static class Projects
    {
        public const string Default = GroupName + ".Projects";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
    }

    public static class DataScopeDemo
    {
        public const string Default = GroupName + ".DataScopeDemo";
    }

    public static class ClientErrorSample
    {
        public const string Default = GroupName + ".ClientErrorSample";
    }
}
