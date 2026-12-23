using Volo.Abp.MultiTenancy;

namespace AbpAdmin.IpRegions;

[IgnoreMultiTenancy]
public class IpLocationCacheItem
{
    public const int SchemaVersion = 1;

    public string? Location { get; set; }
}
