using System;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Modules;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AbpAdmin.HealthChecks;

public sealed class SharedRedisHealthCheck(SharedRedisConnection connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await connection.GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("Redis health check timed out or was cancelled.");
        }
        catch (Exception error)
        {
            return HealthCheckResult.Unhealthy("Redis is unavailable.", error);
        }
    }
}
