using Volo.Abp.Identity;

namespace AbpAdmin;

public static class AbpAdminConsts
{
    public const string DbTablePrefix = "App";
    public const string? DbSchema = null;
    public const string AdminEmailDefaultValue = IdentityDataSeedContributor.AdminEmailDefaultValue;
    public const string AdminPasswordDefaultValue = "1q2w3E*";

    public const string AvatarVersionPropertyName = "AvatarVersion";

    public const string AvatarBlobExtensionPropertyName = "AvatarBlobExtension";
}
