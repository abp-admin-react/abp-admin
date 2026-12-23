using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using AbpAdmin.Tenants;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Saas;

public abstract class TenantConnectionStringTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private const string PlainConnectionString = "Data Source=:memory:;Cache=Shared";

    private readonly AbpAdmin.Tenants.TenantAppService _tenantAppService;
    private readonly ITenantRepository _tenantRepository;
    private readonly TenantManager _tenantManager;
    private readonly TenantConnectionStringProtector _protector;
    private readonly IConnectionStringResolver _connectionStringResolver;
    private readonly ICurrentTenant _currentTenant;
    private readonly ISettingManager _settingManager;
    private readonly IAuditingManager _auditingManager;

    protected TenantConnectionStringTests()
    {
        _tenantAppService = (AbpAdmin.Tenants.TenantAppService)GetRequiredService<Volo.Abp.TenantManagement.TenantAppService>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _tenantManager = GetRequiredService<TenantManager>();
        _protector = GetRequiredService<TenantConnectionStringProtector>();
        _connectionStringResolver = GetRequiredService<IConnectionStringResolver>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _settingManager = GetRequiredService<ISettingManager>();
        _auditingManager = GetRequiredService<IAuditingManager>();
    }

    private async Task<Guid> CreateTenantAsync()
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            var tenant = await _tenantManager.CreateAsync("t" + Guid.NewGuid().ToString("N")[..12]);
            await _tenantRepository.InsertAsync(tenant);
            return tenant.Id;
        });
    }

    [Fact]
    public void Should_Resolve_Our_TenantAppService()
    {
        GetRequiredService<Volo.Abp.TenantManagement.TenantAppService>()
            .ShouldBeAssignableTo<AbpAdmin.Tenants.TenantAppService>();
    }

    [Fact]
    public async Task Should_Store_Encrypted_And_Return_Mask()
    {
        var tenantId = await CreateTenantAsync();

        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            Items =
            {
                new TenantConnectionStringItemInput { Name = "Default", Value = PlainConnectionString }
            }
        });

        var tenant = await WithUnitOfWorkAsync(() => _tenantRepository.GetAsync(tenantId));
        var stored = tenant.FindDefaultConnectionString();
        stored.ShouldNotBeNull();
        stored.ShouldNotBe(PlainConnectionString);
        _protector.DecryptOrPlain(stored).ShouldBe(PlainConnectionString);

        var management = await _tenantAppService.GetConnectionStringsAsync(tenantId);
        management.IsManagementEnabled.ShouldBeTrue();
        management.UseSharedDatabase.ShouldBeFalse();
        management.Items.Count.ShouldBe(1);
        management.Items[0].Name.ShouldBe("Default");
        management.Items[0].Value.ShouldBe(TenantConnectionStringProtector.Mask);

        var defaultValue = await _tenantAppService.GetDefaultConnectionStringAsync(tenantId);
        defaultValue.ShouldBe(TenantConnectionStringProtector.Mask);
    }

    [Fact]
    public async Task Should_Keep_Value_When_Mask_Submitted()
    {
        var tenantId = await CreateTenantAsync();
        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            Items = { new TenantConnectionStringItemInput { Name = "Default", Value = PlainConnectionString } }
        });

        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            Items = { new TenantConnectionStringItemInput { Name = "Default", Value = TenantConnectionStringProtector.Mask } }
        });

        var tenant = await WithUnitOfWorkAsync(() => _tenantRepository.GetAsync(tenantId));
        var stored = tenant.FindDefaultConnectionString();
        stored.ShouldNotBeNull();
        stored.ShouldNotBe(TenantConnectionStringProtector.Mask);
        _protector.DecryptOrPlain(stored).ShouldBe(PlainConnectionString);
    }

    [Fact]
    public async Task Should_Decrypt_When_Resolving_For_Connection_Use()
    {
        var tenantId = await CreateTenantAsync();
        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            Items = { new TenantConnectionStringItemInput { Name = "Default", Value = PlainConnectionString } }
        });

        using (_currentTenant.Change(tenantId))
        {
            var resolved = await _connectionStringResolver.ResolveAsync();
            resolved.ShouldBe(PlainConnectionString);
        }
    }

    [Fact]
    public async Task Should_Remove_All_Records_When_UseSharedDatabase()
    {
        var tenantId = await CreateTenantAsync();
        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            Items =
            {
                new TenantConnectionStringItemInput { Name = "Default", Value = PlainConnectionString },
                new TenantConnectionStringItemInput { Name = "EasyAbpFileManagement", Value = PlainConnectionString }
            }
        });

        await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
        {
            UseSharedDatabase = true
        });

        var tenant = await WithUnitOfWorkAsync(() => _tenantRepository.GetAsync(tenantId));
        tenant.ConnectionStrings.Count.ShouldBe(0);

        var management = await _tenantAppService.GetConnectionStringsAsync(tenantId);
        management.UseSharedDatabase.ShouldBeTrue();
        management.Items.Count.ShouldBe(0);

        using (_currentTenant.Change(tenantId))
        {
            var resolved = await _connectionStringResolver.ResolveAsync();
            resolved.ShouldNotBe(PlainConnectionString);
        }
    }

    [Fact]
    public async Task Should_Reject_Unknown_Database_Name()
    {
        var tenantId = await CreateTenantAsync();

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
            await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
            {
                Items = { new TenantConnectionStringItemInput { Name = "NotARealDatabase", Value = PlainConnectionString } }
            }));
        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Tenants.InvalidTenantConnectionStringName);
    }

    [Fact]
    public async Task Should_List_Only_Databases_Used_By_Tenants()
    {
        var databases = await _tenantAppService.GetAvailableDatabasesAsync();

        databases.ShouldContain("EasyAbpFileManagement");
        databases.ShouldNotContain("Default");
    }

    [RequiresHostDatabaseFact]
    public async Task Should_Check_Connection_String_Without_Persisting()
    {
        var tenantId = await CreateTenantAsync();

        var ok = await _tenantAppService.CheckConnectionStringAsync(tenantId, new CheckTenantConnectionStringInput
        {
            ConnectionString = ResolveHostPgConnectionString()
        });
        ok.IsValid.ShouldBeTrue();
        ok.ErrorMessage.ShouldBeNull();

        var bad = await _tenantAppService.CheckConnectionStringAsync(tenantId, new CheckTenantConnectionStringInput
        {
            ConnectionString = "Host=10.255.255.1;Port=5432;Database=none;Timeout=1"
        });
        bad.IsValid.ShouldBeFalse();
        bad.ErrorMessage.ShouldNotBeNullOrWhiteSpace();

        var tenant = await WithUnitOfWorkAsync(() => _tenantRepository.GetAsync(tenantId));
        tenant.ConnectionStrings.Count.ShouldBe(0);
    }

    private static string ResolveHostPgConnectionString()
    {
        var conn = AbpAdmin.RequiresHostDatabaseFactAttribute.TryResolveOverride();
        if (conn == null)
        {
            throw new System.InvalidOperationException(
                "连接串校验用例需要 PostgreSQL 连接串（宿主已 PG-only）。" +
                "请在 framework-app/AbpAdmin.HttpApi.Host/appsettings.secrets.json 配置 ConnectionStrings:Default。");
        }

        return conn;
    }

    [Fact]
    public async Task Should_Reject_Update_When_Management_Disabled()
    {
        var tenantId = await CreateTenantAsync();

        await _settingManager.SetGlobalAsync(
            AbpAdminSettings.Saas.EnableTenantBasedConnectionStringManagement, "false");

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
            await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
            {
                Items = { new TenantConnectionStringItemInput { Name = "Default", Value = PlainConnectionString } }
            }));
        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Tenants.TenantConnectionStringManagementDisabled);
    }

    [Fact]
    public async Task UpdateConnectionStrings_Plaintext_Should_Not_Enter_Audit_Action_Parameters()
    {
        const string secret = "Host=db;Password=Audit!Leak#42";
        var tenantId = await CreateTenantAsync();

        await _settingManager.SetGlobalAsync(
            AbpAdminSettings.Saas.EnableTenantBasedConnectionStringManagement, "true");

        using (_auditingManager.BeginScope())
        {
            await _tenantAppService.UpdateConnectionStringsAsync(tenantId, new UpdateTenantConnectionStringsInput
            {
                Items = { new TenantConnectionStringItemInput { Name = "Default", Value = secret } }
            });

            var scope = _auditingManager.Current;
            scope.ShouldNotBeNull();
            scope.Log.Actions.Any(a => a.Parameters != null && a.Parameters.Contains(secret))
                .ShouldBeFalse("[DisableAuditing] 应挡住明文连接串进审计动作参数");
        }

        var tenant = await WithUnitOfWorkAsync(() => _tenantRepository.GetAsync(tenantId));
        _protector.DecryptOrPlain(tenant.FindDefaultConnectionString()!).ShouldBe(secret);
    }

    [Fact]
    public async Task CheckConnectionString_Plaintext_Should_Not_Enter_Audit_Action_Parameters()
    {
        const string secret = "Host=10.255.255.1;Port=5432;Password=Audit!Probe#42;Timeout=1";
        var tenantId = await CreateTenantAsync();

        await _settingManager.SetGlobalAsync(
            AbpAdminSettings.Saas.EnableTenantBasedConnectionStringManagement, "true");

        using (_auditingManager.BeginScope())
        {
            await Should.NotThrowAsync(() => _tenantAppService.CheckConnectionStringAsync(
                tenantId, new CheckTenantConnectionStringInput { ConnectionString = secret }));

            var scope = _auditingManager.Current;
            scope.ShouldNotBeNull();
            scope.Log.Actions.Any(a => a.Parameters != null && a.Parameters.Contains(secret))
                .ShouldBeFalse();
        }
    }
}
