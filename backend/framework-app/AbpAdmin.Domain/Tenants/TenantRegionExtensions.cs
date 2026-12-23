using Volo.Abp.Data;

namespace AbpAdmin.Tenants;

public static class TenantRegionExtensions
{
    public static string GetRegion(this IHasExtraProperties properties)
    {
        var region = properties.GetProperty<string>(AbpAdminTenantConsts.RegionPropertyName);
        return string.IsNullOrWhiteSpace(region) ? AbpAdminTenantConsts.DefaultRegion : region!;
    }

    public static void SetRegion(this IHasExtraProperties properties, string region)
    {
        properties.SetProperty(AbpAdminTenantConsts.RegionPropertyName, region);
    }
}
