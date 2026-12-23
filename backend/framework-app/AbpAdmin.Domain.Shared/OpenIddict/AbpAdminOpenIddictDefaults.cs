namespace AbpAdmin.OpenIddict;

public static class AbpAdminOpenIddictDefaults
{
    public static class ClientTypes
    {
        public const string Public = "public";
        public const string Confidential = "confidential";
    }

    public static class ApplicationTypes
    {
        public const string Web = "web";
        public const string Native = "native";
    }

    public static class ConsentTypes
    {
        public const string Explicit = "explicit";
        public const string External = "external";
        public const string Implicit = "implicit";
        public const string Systematic = "systematic";
    }

    public static class GrantTypes
    {
        public const string Passwordless = "passwordless";
        public const string Impersonation = "impersonation";

        public const string LinkedAccount = "linked-account";
    }
}
