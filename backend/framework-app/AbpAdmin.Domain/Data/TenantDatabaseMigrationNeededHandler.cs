using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Tenants;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Data;

public class TenantDatabaseMigrationNeededHandler :
    IDistributedEventHandler<TenantDatabaseMigrationNeededEto>,
    ITransientDependency
{
    public ILogger<TenantDatabaseMigrationNeededHandler> Logger { get; set; }

    private readonly ITenantRepository _tenantRepository;
    private readonly ITenantDatabaseCreator _databaseCreator;
    private readonly TenantConnectionStringProtector _connectionStringProtector;
    private readonly IEnumerable<IAbpAdminDbSchemaMigrator> _dbSchemaMigrators;
    private readonly ICurrentTenant _currentTenant;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public TenantDatabaseMigrationNeededHandler(
        ITenantRepository tenantRepository,
        ITenantDatabaseCreator databaseCreator,
        TenantConnectionStringProtector connectionStringProtector,
        IEnumerable<IAbpAdminDbSchemaMigrator> dbSchemaMigrators,
        ICurrentTenant currentTenant,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _tenantRepository = tenantRepository;
        _databaseCreator = databaseCreator;
        _connectionStringProtector = connectionStringProtector;
        _dbSchemaMigrators = dbSchemaMigrators;
        _currentTenant = currentTenant;
        _unitOfWorkManager = unitOfWorkManager;

        Logger = NullLogger<TenantDatabaseMigrationNeededHandler>.Instance;
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual async Task HandleEventAsync(TenantDatabaseMigrationNeededEto eventData)
    {
        try
        {
            Tenant? tenant;
            using (var uow = _unitOfWorkManager.Begin(requiresNew: true))
            {
                tenant = await _tenantRepository.FindAsync(eventData.TenantId);
                await uow.CompleteAsync();
            }

            if (tenant == null)
            {
                Logger.LogInformation(
                    "Tenant {TenantId} no longer exists, skipping database creation/migration.",
                    eventData.TenantId);
                return;
            }

            var stored = tenant.FindDefaultConnectionString();
            if (stored == null)
            {
                Logger.LogInformation(
                    "Tenant {TenantName} uses the shared database, skipping database creation/migration.",
                    tenant.Name);
                return;
            }

            var connectionString = _connectionStringProtector.DecryptOrPlain(stored);

            Logger.LogInformation("Ensuring database exists for tenant {TenantName}...", tenant.Name);
            await _databaseCreator.CreateIfNotExistsAsync(connectionString);

            Logger.LogInformation("Migrating schema for tenant {TenantName} database...", tenant.Name);
            using (_currentTenant.Change(eventData.TenantId, tenant.Name))
            {
                foreach (var migrator in _dbSchemaMigrators)
                {
                    await migrator.MigrateAsync();
                }
            }

            Logger.LogInformation(
                "Tenant {TenantName} database ensured and migrated successfully.", tenant.Name);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex,
                "Tenant database creation/migration failed for tenant {TenantId}. " +
                "Retry by re-saving the tenant connection string or re-running DbMigrator (idempotent).",
                eventData.TenantId);
        }
    }
}
