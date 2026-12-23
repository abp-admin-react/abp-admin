using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Features;
using EasyAbp.FileManagement.Files;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using File = EasyAbp.FileManagement.Files.File;

namespace AbpAdmin.Files;

public class FileStorageQuotaChecker : ISingletonDependency
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> TenantGates = new();

    private readonly IServiceScopeFactory _scopeFactory;

    public FileStorageQuotaChecker(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public virtual async Task CheckAsync(long incomingBytes)
    {
        if (incomingBytes <= 0)
        {
            return;
        }

        using (var probeScope = _scopeFactory.CreateScope())
        {
            var tenantId = probeScope.ServiceProvider.GetRequiredService<ICurrentTenant>().Id;
            var gate = TenantGates.GetOrAdd(tenantId ?? Guid.Empty, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                await CheckInternalAsync(tenantId, incomingBytes);
            }
            finally
            {
                gate.Release();
            }
        }
    }

    private async Task CheckInternalAsync(Guid? tenantId, long incomingBytes)
    {
        using var scope = _scopeFactory.CreateScope();
        var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        using var uow = uowManager.Begin(requiresNew: true);
        var featureChecker = scope.ServiceProvider.GetRequiredService<IFeatureChecker>();
        var fileRepository = scope.ServiceProvider.GetRequiredService<IRepository<File, Guid>>();
        var asyncExecuter = scope.ServiceProvider.GetRequiredService<IAsyncQueryableExecuter>();

        var quotaText = await featureChecker.GetOrNullAsync(AbpAdminFeatures.FileManagementStorageQuotaBytes);
        if (string.IsNullOrWhiteSpace(quotaText) || !long.TryParse(quotaText, out var quota) || quota <= 0)
        {
            return;
        }

        var queryable = await fileRepository.GetQueryableAsync();
        var used = await asyncExecuter.SumAsync(
            queryable
                .Where(x => x.TenantId == tenantId && x.FileType == FileType.RegularFile)
                .Select(x => x.ByteSize));
        if (used + incomingBytes > quota)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Files.StorageQuotaExceeded)
                .WithData("Used", used)
                .WithData("Quota", quota);
        }

        await uow.CompleteAsync();
    }
}
