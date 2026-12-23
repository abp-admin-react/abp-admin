using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.HealthChecks;

public sealed class AbpAdminDatabaseCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    private readonly SemaphoreSlim _query = new(1, 1);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await _query.WaitAsync(cancellationToken);
            return await QueryAsync(cancellationToken).WaitAsync(context.Registration.Timeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("Database health check was cancelled.");
        }
        catch (TimeoutException)
        {
            return HealthCheckResult.Unhealthy("Database health check timed out.");
        }
    }

    private async Task<HealthCheckResult> QueryAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            using var work = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>()
                .Begin(requiresNew: true, isTransactional: false);
            var roles = scope.ServiceProvider.GetRequiredService<IIdentityRoleRepository>();
            await roles.GetListAsync(sorting: nameof(IdentityRole.Id), maxResultCount: 1,
                cancellationToken: cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await work.CompleteAsync(cancellationToken);
            return HealthCheckResult.Healthy("Could connect to database and get record.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("Database health check timed out or was cancelled.");
        }
        catch (Exception e)
        {
            return HealthCheckResult.Unhealthy("Error when trying to get database record.", e);
        }
        finally
        {
            _query.Release();
        }
    }
}
