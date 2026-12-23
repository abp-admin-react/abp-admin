using Volo.Abp.MultiTenancy;

namespace AbpAdmin.OperationLogs;

[IgnoreMultiTenancy]
public class OperationLogNameCacheItem
{
    public const int SchemaVersion = 1;

    public string? Name { get; set; }
}
