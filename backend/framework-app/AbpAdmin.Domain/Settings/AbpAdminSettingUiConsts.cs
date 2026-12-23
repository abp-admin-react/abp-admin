namespace AbpAdmin.Settings;

public static class AbpAdminSettingUiConsts
{
    // 外部约束：EasyAbp SettingUi 2.10 未定义密码控件。修改风险：回退到文本框会暴露输入的密钥。
    public const string PasswordType = "password";

    public static class Groups
    {
        public const string System = "System";
        public const string Account = "Account";
        public const string Saas = "Saas";
        public const string Audit = "Audit";
        public const string Sms = "Sms";
    }
}
