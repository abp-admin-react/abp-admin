using System;
using AbpAdmin.Elasticsearch;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AbpAdmin.HealthChecks;

public static class HealthChecksBuilderExtensions
{
    public static void AddAbpAdminHealthChecks(this IServiceCollection services)
    {
        var healthChecksBuilder = services.AddHealthChecks();
        services.AddSingleton<AbpAdminDatabaseCheck>();
        healthChecksBuilder.AddCheck<AbpAdminDatabaseCheck>(
            "AbpAdmin DbContext Check", tags: ["database"], timeout: TimeSpan.FromSeconds(2));

        var configuration = services.GetConfiguration();
        var elasticsearchOptions = configuration
            .GetSection(AbpAdminElasticsearchOptions.SectionName)
            .Get<AbpAdminElasticsearchOptions>() ?? new AbpAdminElasticsearchOptions();
        if (elasticsearchOptions.IsUsable)
        {
            healthChecksBuilder.AddCheck<ElasticsearchHealthCheck>("Elasticsearch", tags: new string[] { "storage" });
        }

        services.ConfigureHealthCheckEndpoint("/health-status");

        var healthCheckUrl = configuration["App:HealthCheckUrl"];

        if (string.IsNullOrEmpty(healthCheckUrl))
        {
            healthCheckUrl = "/health-status";
        }

        var healthChecksUiBuilder = services.AddHealthChecksUI(settings =>
        {
            settings.AddHealthCheckEndpoint("AbpAdmin Health Status", configuration["App:HealthUiCheckUrl"] ?? healthCheckUrl);
        });

        healthChecksUiBuilder.AddInMemoryStorage();

        services.MapHealthChecksUiEndpoints(options =>
        {
            options.UIPath = "/health-ui";
            options.ApiPath = "/health-api";
        });
    }

    private static IServiceCollection ConfigureHealthCheckEndpoint(this IServiceCollection services, string path)
    {
        services.Configure<AbpEndpointRouterOptions>(options =>
        {
            options.EndpointConfigureActions.Add(endpointContext =>
            {
                endpointContext.Endpoints.MapHealthChecks(
                    new PathString(path.EnsureStartsWith('/')),
                    new HealthCheckOptions
                    {
                        Predicate = _ => true,
                        ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponseNoExceptionDetails,
                        AllowCachingResponses = false,
                    })
                    .AllowAnonymous();
            });
        });

        return services;
    }

    private static IServiceCollection MapHealthChecksUiEndpoints(this IServiceCollection services, Action<global::HealthChecks.UI.Configuration.Options>? setupOption = null)
    {
        services.Configure<AbpEndpointRouterOptions>(routerOptions =>
        {
            routerOptions.EndpointConfigureActions.Add(endpointContext =>
            {
                endpointContext.Endpoints.MapHealthChecksUI(setupOption);
            });
        });

        return services;
    }
}
