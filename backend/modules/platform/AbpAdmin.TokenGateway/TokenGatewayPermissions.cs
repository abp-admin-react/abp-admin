namespace AbpAdmin.TokenGateway;

public static class TokenGatewayPermissions
{
    public const string GroupName = "TokenGateway";

    public static class Plans
    {
        public const string Default = GroupName + ".Plans";
        public const string Manage = Default + ".Manage";
    }
}
