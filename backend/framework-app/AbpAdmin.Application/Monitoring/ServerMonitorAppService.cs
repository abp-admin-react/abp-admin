using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

namespace AbpAdmin.Monitoring;

/// <summary>查询服务器与当前进程的运行状态。</summary>
[Authorize(AbpAdminPermissions.ServerMonitor.Default)]
public class ServerMonitorAppService : AbpAdminAppService, IServerMonitorAppService
{
    public virtual async Task<ServerMonitorDto> GetAsync()
    {
        using var process = Process.GetCurrentProcess();
        var gcInfo = GC.GetGCMemoryInfo();
        ThreadPool.GetMinThreads(out var minWorkerThreads, out _);
        ThreadPool.GetAvailableThreads(out var availableWorkerThreads, out _);

        var dto = new ServerMonitorDto
        {
            MachineName = Environment.MachineName,
            OsDescription = RuntimeInformation.OSDescription,
            OsArchitecture = RuntimeInformation.OSArchitecture.ToString(),
            ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            ProcessorCount = Environment.ProcessorCount,
            DotNetVersion = Environment.Version.ToString(),
            ProcessStartTimeUtc = process.StartTime.ToUniversalTime(),
            UptimeSeconds = (long)(DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalSeconds,
            WorkingSetBytes = process.WorkingSet64,
            PrivateMemoryBytes = process.PrivateMemorySize64,
            GcHeapSizeBytes = gcInfo.HeapSizeBytes,
            GcTotalMemoryLimitBytes = gcInfo.TotalAvailableMemoryBytes,
            IsServerGc = System.Runtime.GCSettings.IsServerGC,
            Gen0Collections = GC.CollectionCount(0),
            Gen1Collections = GC.CollectionCount(1),
            Gen2Collections = GC.CollectionCount(2),
            ThreadCount = process.Threads.Count,
            ThreadPoolAvailableWorkerThreads = availableWorkerThreads,
            ThreadPoolMinWorkerThreads = minWorkerThreads,
            Disks = DriveInfo.GetDrives()
                .Where(d => d.IsReady)
                .Select(d => new DiskInfoDto
                {
                    Name = d.Name,
                    DriveFormat = d.DriveFormat,
                    TotalBytes = d.TotalSize,
                    FreeBytes = d.AvailableFreeSpace
                })
                .ToList()
        };

        dto.ProcessCpuUsagePercent = await SampleProcessCpuUsageAsync(
            process, Environment.ProcessorCount, Logger);
        return dto;
    }

    protected static async Task<double?> SampleProcessCpuUsageAsync(
        Process process, int processorCount, ILogger logger)
    {
        if (processorCount <= 0)
        {
            return null;
        }

        try
        {
            var first = process.TotalProcessorTime;
            var watch = Stopwatch.StartNew();
            await Task.Delay(300);
            var second = process.TotalProcessorTime;
            watch.Stop();

            var cpuUsedMs = (second - first).TotalMilliseconds;
            var totalMs = watch.ElapsedMilliseconds * processorCount;
            if (totalMs <= 0)
            {
                return null;
            }

            return Math.Round(cpuUsedMs / totalMs * 100, 1);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Process CPU usage sampling failed.");
            return null;
        }
    }
}
