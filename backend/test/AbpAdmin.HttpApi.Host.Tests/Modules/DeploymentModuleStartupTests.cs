using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Data;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Ledger.Permissions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Modules.Tests;

public class DeploymentModuleStartupTests
{
    [RequiresHostDatabaseFact]
    public async Task UpToDate_Schema_Preserves_Module_Choices_And_Upgrades_Host_And_Tenant_Administrators()
    {
        var baseConnection = AbpAdminTestPg.ContainerConnectionString;
        var schema = "module_startup_" + Guid.NewGuid().ToString("N");
        await using var connection = new NpgsqlConnection(baseConnection);
        await connection.OpenAsync();
        await using (var command = new NpgsqlCommand($"CREATE SCHEMA {schema}", connection)) await command.ExecuteNonQueryAsync();
        var moduleConnection = new NpgsqlConnectionStringBuilder(baseConnection) { SearchPath = schema }.ConnectionString;
        try
        {
            using (var db = new AbpAdminDbContext(new DbContextOptionsBuilder<AbpAdminDbContext>().UseNpgsql(moduleConnection).Options))
                await db.Database.MigrateAsync();
            var builder = await HostUnderTest.CreateBuilderAsync(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = moduleConnection,
                ["Database:AutoMigrateOnStartup"] = "true",
                ["Modules:InitializationMode"] = "Upgrade",
                ["Redis:IsEnabled"] = "false"
            }, useAutofac: true);
            var schemas = Substitute.For<IAbpAdminDbSchemaMigrator>();
            schemas.HasPendingAsync().Returns(false);
            builder.Services.RemoveAll<IAbpAdminDbSchemaMigrator>();
            builder.Services.AddSingleton(schemas);
            await using var app = builder.Build();
            var hostModule = new AbpAdminHttpApiHostModule();
            await hostModule.MigrateSchemaIfConfiguredAsync(new ApplicationInitializationContext(app.Services));
            using var scope = app.Services.CreateScope();
            var reader = scope.ServiceProvider.GetRequiredService<IDeploymentModuleStateReader>();
            var initial = await reader.GetAsync();
            initial.Initialized.ShouldBeTrue();
            initial.IsEnabled(DeploymentModuleIds.Orders).ShouldBeTrue();
            var changed = await scope.ServiceProvider.GetRequiredService<DeploymentModuleManager>()
                .UpdateAsync(DeploymentModuleIds.Orders, false, initial.Version);

            var tenantId = Guid.NewGuid();
            await using var setup = new NpgsqlConnection(moduleConnection);
            await setup.OpenAsync();
            await using var insert = new NpgsqlCommand("""
                INSERT INTO "AbpTenants" ("Id","Name","NormalizedName","EntityVersion","ExtraProperties","ConcurrencyStamp","CreationTime")
                VALUES (@tenant,'upgrade','UPGRADE',0,'{}','1',now());
                INSERT INTO "AbpRoles" ("Id","TenantId","Name","NormalizedName","IsDefault","IsStatic","IsPublic",
                    "EntityVersion","CreationTime","ExtraProperties","ConcurrencyStamp")
                VALUES (gen_random_uuid(),NULL,'admin','ADMIN',false,true,true,0,now(),'{}','1'),
                       (gen_random_uuid(),@tenant,'admin','ADMIN',false,true,true,0,now(),'{}','1');
                """, setup);
            insert.Parameters.AddWithValue("tenant", tenantId);
            await insert.ExecuteNonQueryAsync();
            await Task.WhenAll(
                hostModule.MigrateSchemaIfConfiguredAsync(new ApplicationInitializationContext(app.Services)),
                hostModule.MigrateSchemaIfConfiguredAsync(new ApplicationInitializationContext(app.Services)));
            var repeated = await reader.GetAsync();
            repeated.Version.ShouldBe(changed.Snapshot.Version);
            repeated.IsEnabled(DeploymentModuleIds.Orders).ShouldBeFalse();
            await schemas.DidNotReceive().MigrateAsync();

            var services = scope.ServiceProvider;
            foreach (var id in new Guid?[] { null, tenantId })
            {
                using var tenant = services.GetRequiredService<ICurrentTenant>().Change(id);
                using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
                var grants = await services.GetRequiredService<IPermissionGrantRepository>().GetListAsync("R", "admin");
                var names = grants.Select(g => g.Name).ToArray();
                names.Distinct().Count().ShouldBe(names.Length);
                names.ShouldContain(IdentityPermissions.Roles.ManagePermissions);
                names.Contains(DeploymentModulePermissions.Update).ShouldBe(!id.HasValue);
                names.ShouldNotContain(FinancePermissions.Adjust.ApproveOwn);
                (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("admin")).ShouldBeNull();
                await work.CompleteAsync();
            }
        }
        finally
        {
            await using var command = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", connection);
            await command.ExecuteNonQueryAsync();
        }
    }
}
