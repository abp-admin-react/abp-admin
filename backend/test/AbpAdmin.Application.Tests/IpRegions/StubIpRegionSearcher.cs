namespace AbpAdmin.IpRegions;

public sealed class StubIpRegionSearcher : IIpRegionSearcher
{
    public const string MissIp = "1.1.1.1";

    public string? Search(string ip)
    {
        return ip switch
        {
            MissIp => null,
            _ => "中国|0|浙江省|杭州市|电信",
        };
    }
}
