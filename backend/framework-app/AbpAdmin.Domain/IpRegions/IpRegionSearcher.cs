using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using IP2Region.Net.Abstractions;
using IP2Region.Net.XDB;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.IpRegions;

public class IpRegionSearcher : IIpRegionSearcher, ISingletonDependency
{
    private readonly ISearcher? _searcherV4;
    private readonly ISearcher? _searcherV6;

    public IpRegionSearcher(
        IConfiguration configuration,
        IHostEnvironment hostEnvironment,
        ILogger<IpRegionSearcher> logger)
    {
        _searcherV4 = TryCreateSearcher(
            configuration["IpRegion:DbPath"], "IPv4", hostEnvironment, logger);
        _searcherV6 = TryCreateSearcher(
            configuration["IpRegion:DbPathV6"], "IPv6", hostEnvironment, logger);

        if (_searcherV4 == null && _searcherV6 == null)
        {
            logger.LogInformation("IPv4/IPv6 归属地库均未启用，IP 归属地功能关闭。");
        }
    }

    public string? Search(string ip)
    {
        if (!IPAddress.TryParse(ip, out var address))
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var searcher = address.AddressFamily == AddressFamily.InterNetwork
            ? _searcherV4
            : _searcherV6;
        if (searcher == null)
        {
            return null;
        }

        try
        {
            return searcher.Search(address.ToString());
        }
        catch
        {
            return null;
        }
    }

    private static ISearcher? TryCreateSearcher(
        string? dbPath, string stackName, IHostEnvironment hostEnvironment, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            logger.LogInformation(
                "未配置 IpRegion:{Stack} 库路径，{Stack} 归属地方向未启用。", stackName, stackName);
            return null;
        }

        try
        {
            if (!Path.IsPathRooted(dbPath))
            {
                dbPath = Path.Combine(hostEnvironment.ContentRootPath, dbPath);
            }

            if (!File.Exists(dbPath))
            {
                logger.LogWarning(
                    "IP 归属地库文件不存在：{DbPath}，{Stack} 方向未启用。", dbPath, stackName);
                return null;
            }

            return new Searcher(CachePolicy.Content, dbPath);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "IP 归属地库加载失败：{DbPath}，{Stack} 方向未启用。", dbPath, stackName);
            return null;
        }
    }
}
