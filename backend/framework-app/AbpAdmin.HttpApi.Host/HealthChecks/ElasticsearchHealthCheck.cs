using System;
using System.Threading;
using System.Threading.Tasks;
using Elastic.Clients.Elasticsearch;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AbpAdmin.HealthChecks;

public class ElasticsearchHealthCheck : IHealthCheck
{
    private readonly ElasticsearchClient _client;

    public ElasticsearchHealthCheck(ElasticsearchClient client)
    {
        _client = client;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.PingAsync(cancellationToken: cancellationToken);
            return response.IsValidResponse
                ? HealthCheckResult.Healthy("Could connect to Elasticsearch.")
                : HealthCheckResult.Unhealthy("Elasticsearch ping failed.");
        }
        catch (OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Elasticsearch health check was cancelled or timed out.");
        }
        catch (Exception e)
        {
            return HealthCheckResult.Unhealthy("Error when trying to connect to Elasticsearch.", e);
        }
    }
}
