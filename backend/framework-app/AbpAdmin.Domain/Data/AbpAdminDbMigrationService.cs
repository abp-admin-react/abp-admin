using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using AbpAdmin.MultiTenancy;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Data;

public class AbpAdminDbMigrationService : ITransientDependency
{
    public ILogger<AbpAdminDbMigrationService> Logger { get; set; }

    private readonly IDataSeeder _dataSeeder;
    private readonly IEnumerable<IAbpAdminDbSchemaMigrator> _dbSchemaMigrators;
    private readonly ITenantRepository _tenantRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IConfiguration _configuration;

    public AbpAdminDbMigrationService(
        IDataSeeder dataSeeder,
        ITenantRepository tenantRepository,
        ICurrentTenant currentTenant,
        IEnumerable<IAbpAdminDbSchemaMigrator> dbSchemaMigrators,
        IConfiguration configuration)
    {
        _dataSeeder = dataSeeder;
        _tenantRepository = tenantRepository;
        _currentTenant = currentTenant;
        _dbSchemaMigrators = dbSchemaMigrators;
        _configuration = configuration;

        Logger = NullLogger<AbpAdminDbMigrationService>.Instance;
    }

    public async Task MigrateAsync()
    {
        var adminPassword = ResolveAdminPassword(_configuration);
        if (adminPassword == AbpAdminConsts.AdminPasswordDefaultValue)
        {
            Logger.LogWarning("Using the public template administrator password for local development.");
        }

        Logger.LogInformation("Started database migrations...");

        await MigrateDatabaseSchemaAsync();
        await SeedDataAsync(adminPassword);

        Logger.LogInformation($"Successfully completed host database migrations.");

        if (MultiTenancyConsts.IsEnabled)
        {
            var tenants = await _tenantRepository.GetListAsync(includeDetails: true);

            var migratedDatabaseSchemas = new HashSet<string>();
            var failures = new List<(string TenantName, Exception Error)>();

            foreach (var tenant in tenants)
            {
                try
                {
                    using (_currentTenant.Change(tenant.Id))
                    {
                        if (tenant.ConnectionStrings.Count > 0)
                        {
                            var tenantConnectionStrings = tenant.ConnectionStrings
                                .Select(x => x.Value)
                                .ToList();

                            if (!migratedDatabaseSchemas.IsSupersetOf(tenantConnectionStrings))
                            {
                                await MigrateDatabaseSchemaAsync(tenant);

                                migratedDatabaseSchemas.AddIfNotContains(tenantConnectionStrings);
                            }
                        }

                        await SeedDataAsync(adminPassword, tenant);
                    }

                    Logger.LogInformation($"Successfully completed {tenant.Name} tenant database migrations.");
                }
                catch (Exception ex)
                {
                    failures.Add((tenant.Name, ex));
                    Logger.LogError(ex, $"Tenant '{tenant.Name}' database migration failed, continuing with remaining tenants.");
                }
            }

            if (failures.Count > 0)
            {
                throw new AggregateException(
                    $"{failures.Count} 个租户数据库迁移失败：{string.Join(", ", failures.Select(f => f.TenantName))}",
                    failures.Select(f => f.Error));
            }

            Logger.LogInformation("Successfully completed all database migrations.");
        }
        Logger.LogInformation("You can safely end this process...");
    }

    private async Task MigrateDatabaseSchemaAsync(Tenant? tenant = null)
    {
        Logger.LogInformation(
            $"Migrating schema for {(tenant == null ? "host" : tenant.Name + " tenant")} database...");

        foreach (var migrator in _dbSchemaMigrators)
        {
            Logger.LogInformation($"Running schema migrator: {migrator.GetType().FullName}");
            await migrator.MigrateAsync();
        }
    }

    internal static string ResolveAdminPassword(IConfiguration configuration)
    {
        var adminPassword = configuration["Identity:AdminPassword"];
        if (!string.IsNullOrWhiteSpace(adminPassword) &&
            adminPassword != AbpAdminConsts.AdminPasswordDefaultValue)
        {
            return adminPassword;
        }

        var dockerBind = configuration["Identity:LocalDockerBindAddress"];
        var allowDefault = dockerBind is null
            ? configuration.GetValue<bool>("Identity:AllowDefaultAdminPassword")
            : IsLoopbackAddress(dockerBind) &&
              IsLoopbackOrigin(configuration["OpenIddict:Applications:AbpAdmin_App:RootUrl"]);

        if (!allowDefault)
        {
            throw new AbpInitializationException(
                "Identity:AdminPassword 必须设置为非模板口令。公开默认口令仅适用于回环 Docker 体验栈或显式允许的本地开发环境。");
        }

        return AbpAdminConsts.AdminPasswordDefaultValue;
    }

    private static bool IsLoopbackAddress(string host) =>
        IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);

    private static bool IsLoopbackOrigin(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var origin) &&
        origin.Scheme is "http" or "https" &&
        origin.UserInfo.Length == 0 &&
        origin.AbsolutePath == "/" &&
        origin.Query.Length == 0 &&
        origin.Fragment.Length == 0 &&
        (origin.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IsLoopbackAddress(origin.Host));

    private async Task SeedDataAsync(string adminPassword, Tenant? tenant = null)
    {
        Logger.LogInformation($"Executing {(tenant == null ? "host" : tenant.Name + " tenant")} database seed...");

        await _dataSeeder.SeedAsync(new DataSeedContext(tenant?.Id)
            .WithProperty(IdentityDataSeedContributor.AdminEmailPropertyName,
                AbpAdminConsts.AdminEmailDefaultValue)
            .WithProperty(IdentityDataSeedContributor.AdminPasswordPropertyName,
                adminPassword)
            .WithProperty(DataSeederExtensions.SeedInSeparateUow, true)
            .WithProperty(DataSeederExtensions.SeedInSeparateUowRequiresNew, true)
        );
    }
}
