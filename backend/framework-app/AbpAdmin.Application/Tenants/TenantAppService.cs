using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Data;
using AbpAdmin.Editions;
using AbpAdmin.Grids;
using AbpAdmin.Localization;
using AbpAdmin.Menus;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using AbpAdmin.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;
using Volo.Abp.Uow;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.EventBus.Local;
using Volo.Abp.MultiTenancy;
using Volo.Abp.ObjectExtending;
using Volo.Abp.Settings;
using Volo.Abp.TenantManagement;
using Volo.Abp.Validation;
using Volo.Abp;

namespace AbpAdmin.Tenants;

/// <summary>管理租户及其连接串。原生租户接口和扩展接口均不返回连接串明文。</summary>
[Authorize(TenantManagementPermissions.Tenants.Default)]
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(ITenantAppService), typeof(Volo.Abp.TenantManagement.TenantAppService), IncludeSelf = true)]
public class TenantAppService : Volo.Abp.TenantManagement.TenantAppService
{
    private readonly TenantConnectionStringProtector _connectionStringProtector;
    private readonly AbpDbConnectionOptions _dbConnectionOptions;
    private readonly TenantPackageManager _tenantPackageManager;
    private readonly MenuManager _menuManager;
    private readonly IStringLocalizer<AbpAdminResource> _abpAdminLocalizer;

    public TenantAppService(
        ITenantRepository tenantRepository,
        ITenantManager tenantManager,
        IDataSeeder dataSeeder,
        IDistributedEventBus distributedEventBus,
        ILocalEventBus localEventBus,
        TenantConnectionStringProtector connectionStringProtector,
        IOptions<AbpDbConnectionOptions> dbConnectionOptions,
        TenantPackageManager tenantPackageManager,
        MenuManager menuManager,
        IStringLocalizer<AbpAdminResource> abpAdminLocalizer)
        : base(tenantRepository, tenantManager, dataSeeder, distributedEventBus, localEventBus)
    {
        _connectionStringProtector = connectionStringProtector;
        _dbConnectionOptions = dbConnectionOptions.Value;
        _tenantPackageManager = tenantPackageManager;
        _menuManager = menuManager;
        _abpAdminLocalizer = abpAdminLocalizer;
    }

    public virtual async Task<PagedResultDto<TenantDto>> QueryAsync(GridQueryInput input)
    {
        var canReadEditions = await AuthorizationService.IsGrantedAsync(AbpAdminPermissions.Editions.Default);
        var canReadPackages = await AuthorizationService.IsGrantedAsync(AbpAdminPermissions.TenantPackages.Default);
        var rows = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
            .TenantsAsync(canReadEditions, canReadPackages);
        var grid = new GridQueryDefinition<TenantGridRecord>()
            .SearchableField("name", x => x.Tenant.Name)
            .SearchableField("id", x => x.Tenant.Id)
            .SearchableField("edition", x => x.Edition)
            .Field("activationState", x => x.ActivationState)
            .Field("editionEnd", x => x.EditionEnd);
        if (canReadPackages) grid.SearchableField("package", x => x.Package);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "name", false, x => x.Tenant.Id, x =>
        {
            var dto = ObjectMapper.Map<Tenant, TenantDto>(x.Tenant);
            if (canReadPackages) dto.ExtraProperties["PackageName"] = x.Package;
            dto.ExtraProperties[AbpAdminTenantConsts.ActivationStatePropertyName] = x.ActivationState;
            dto.ExtraProperties[AbpAdminTenantConsts.EditionEndDateUtcPropertyName] = x.EditionEnd;
            return dto;
        });
        return new(page.TotalCount, page.Items);
    }

    /// <summary>普通编辑仅维护租户资料与激活设置，不能走扩展字段修改版本和菜单来源。</summary>
    /// <param name="id">目标租户。</param>
    /// <param name="input">名称、激活设置和原并发戳。</param>
    /// <returns>更新后的租户资料。</returns>
    /// <exception cref="AbpValidationException">请求夹带需要独立检查的订阅或套餐字段。</exception>
    [Authorize(TenantManagementPermissions.Tenants.Update)]
    public override Task<TenantDto> UpdateAsync(Guid id, TenantUpdateDto input)
    {
        CheckTenantProperties(input.ExtraProperties);
        return base.UpdateAsync(id, input);
    }

    private static void CheckTenantProperties(ExtraPropertyDictionary properties)
    {
        if (properties.ContainsKey(EditionConsts.TenantEditionPropertyName) ||
            properties.ContainsKey(AbpAdminTenantConsts.EditionEndDateUtcPropertyName) ||
            properties.ContainsKey(AbpAdminTenantConsts.PackageIdPropertyName))
            throw new AbpValidationException("请通过版本与续期或菜单套餐操作修改订阅配置。");
    }

    [Authorize(TenantManagementPermissions.Tenants.Create)]
    [UnitOfWork(isTransactional: true)]
    public override Task<TenantDto> CreateAsync(TenantCreateDto input) => CreateTenantAsync(input, null, null);

    [Authorize(TenantManagementPermissions.Tenants.Create)]
    [Microsoft.AspNetCore.Mvc.HttpPost("/api/app/tenant/with-options")]
    [UnitOfWork(isTransactional: true)]
    public virtual Task<TenantDto> CreateWithOptionsAsync(CreateTenantWithOptionsDto input) =>
        CreateTenantAsync(input, input.EditionId, input.PackageId);

    private async Task<TenantDto> CreateTenantAsync(TenantCreateDto input, Guid? editionId, Guid? packageId)
    {
        CheckTenantProperties(input.ExtraProperties);
        if (packageId.HasValue)
        {
            await AuthorizationService.CheckAsync(TenantManagementPermissions.Tenants.Update);
            await AuthorizationService.CheckAsync(AbpAdminPermissions.TenantPackages.Default);
        }

        using var transaction = CurrentUnitOfWork?.Options.IsTransactional == true
            ? null : UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var tenant = await TenantManager.CreateAsync(input.Name);
        tenant.SetRegion(AbpAdminTenantConsts.DefaultRegion);
        input.MapExtraPropertiesTo(tenant);
        var allowedMenus = await _tenantPackageManager.GetPackageMenuIdsAsync(packageId);
        TenantPackageManager.SetSource(tenant, packageId);
        await TenantRepository.InsertAsync(tenant);

        if (CurrentUnitOfWork != null)
        {
            await CurrentUnitOfWork.SaveChangesAsync();
        }

        if (editionId.HasValue)
            await LazyServiceProvider.LazyGetRequiredService<IEditionAppService>()
                .SetTenantEditionAsync(tenant.Id, editionId);

        await DistributedEventBus.PublishAsync(new TenantCreatedEto
        {
            Id = tenant.Id,
            Name = tenant.Name,
            Properties =
            {
                { "AdminEmail", input.AdminEmailAddress },
                { "AdminPassword", input.AdminPassword }
            }
        });

        using (CurrentTenant.Change(tenant.Id, tenant.Name))
        {
            await DataSeeder.SeedAsync(
                new DataSeedContext(tenant.Id)
                    .WithProperty("AdminEmail", input.AdminEmailAddress)
                    .WithProperty("AdminPassword", input.AdminPassword)
            );
            if (allowedMenus != null)
                await _menuManager.InitializeTenantMenusAsync(tenant.Id, allowedMenus);
        }

        if (transaction != null) await transaction.CompleteAsync();
        return ObjectMapper.Map<Tenant, TenantDto>(tenant);
    }

    [Microsoft.AspNetCore.Mvc.HttpPut("/api/app/tenant/{id}/subscription")]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("租户管理", "版本与续期", BizNo = "{{id}}",
        Success = "已更新租户 {{tenant(id)}} 的版本或期限")]
    public virtual async Task UpdateSubscriptionAsync(Guid id, UpdateTenantSubscriptionDto input)
    {
        if (CurrentTenant.IsAvailable)
            throw new BusinessException(AbpAdminDomainErrorCodes.HostSideOnly);
        if (input.ChangeExpiry)
            await AuthorizationService.CheckAsync(TenantManagementPermissions.Tenants.Update);

        var tenant = await TenantRepository.GetAsync(id);
        if (string.IsNullOrWhiteSpace(input.ConcurrencyStamp) || tenant.ConcurrencyStamp != input.ConcurrencyStamp)
            throw new BusinessException(ClientErrorCodes.Conflict);

        try
        {
            if (input.ChangeEdition)
                await LazyServiceProvider.LazyGetRequiredService<IEditionAppService>()
                    .SetTenantEditionAsync(id, input.EditionId);

            if (input.ChangeExpiry)
            {
                tenant.SetProperty(AbpAdminTenantConsts.EditionEndDateUtcPropertyName, input.EditionEndDateUtc?.UtcDateTime);
                await TenantRepository.UpdateAsync(tenant);
            }
            if (CurrentUnitOfWork != null)
                await CurrentUnitOfWork.SaveChangesAsync();
        }
        catch (AbpDbConcurrencyException ex)
        {
            throw new BusinessException(ClientErrorCodes.Conflict, innerException: ex);
        }
    }

    /// <summary>读取当前菜单与目标模板的差异，不写入空树或套餐关联。</summary>
    /// <param name="id">目标租户。</param>
    /// <param name="input">显式选择的套餐或全量模板。</param>
    /// <returns>页面变更清单及对应的版本标识，供本次确认提交。</returns>
    /// <exception cref="BusinessException">租户上下文不符、模板或套餐不可用。</exception>
    [Authorize(TenantManagementPermissions.Tenants.Update)]
    [Authorize(AbpAdminPermissions.TenantPackages.Default)]
    [Microsoft.AspNetCore.Mvc.HttpPost("/api/app/tenant/{id}/package-preview")]
    public virtual async Task<TenantPackagePreviewDto> PreviewPackageAsync(Guid id, PreviewTenantPackageDto input)
    {
        if (CurrentTenant.IsAvailable)
            throw new BusinessException(AbpAdminDomainErrorCodes.HostSideOnly);
        var tenant = await TenantRepository.GetAsync(id);
        using (CurrentTenant.Change(tenant.Id, tenant.Name))
        {
            var (added, removed, stamp) = await _menuManager.PreviewResetAsync(tenant, input.PackageId);
            return new TenantPackagePreviewDto { Added = added, Removed = removed, PreviewStamp = stamp };
        }
    }

    /// <summary>菜单重置与套餐关联共用事务。预览过期或保存冲突时保留原有配置。</summary>
    /// <param name="id">目标租户。</param>
    /// <param name="input">预览时选定的套餐和版本标识。</param>
    /// <returns>更新菜单和套餐来源，保留原角色授权。</returns>
    /// <exception cref="BusinessException">租户上下文不符、套餐不可用或预览已过期。</exception>
    [Authorize(TenantManagementPermissions.Tenants.Update)]
    [Authorize(AbpAdminPermissions.TenantPackages.Default)]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("租户管理", "应用套餐", BizNo = "{{id}}",
        Success = "已重置租户 {{tenant(id)}} 的菜单，来源为{{menuSource}}{{tenantPackage(input.packageId)}}")]
    public virtual async Task ApplyPackageAsync(Guid id, ApplyTenantPackageDto input)
    {
        if (CurrentTenant.IsAvailable)
            throw new BusinessException(AbpAdminDomainErrorCodes.HostSideOnly);
        using var transaction = CurrentUnitOfWork?.Options.IsTransactional == true
            ? null : UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var tenant = await TenantRepository.GetAsync(id);
        try
        {
            using (CurrentTenant.Change(tenant.Id, tenant.Name))
                await _menuManager.ResetTenantMenusAsync(tenant, input.PackageId, input.PreviewStamp);

            TenantPackageManager.SetSource(tenant, input.PackageId);
            await TenantRepository.UpdateAsync(tenant, autoSave: true);
            if (transaction != null) await transaction.CompleteAsync();
        }
        catch (AbpDbConcurrencyException ex)
        {
            throw new BusinessException(ClientErrorCodes.Conflict, innerException: ex);
        }
        OperationLogScope.Set("menuSource", input.PackageId.HasValue ? "套餐 " : "全量模板");
    }

    /// <summary>
    /// 管理侧 API 永不返回明文：有值时返回固定掩码。
    /// </summary>
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    public override async Task<string?> GetDefaultConnectionStringAsync(Guid id)
    {
        var value = await base.GetDefaultConnectionStringAsync(id);
        return string.IsNullOrEmpty(value) ? value : TenantConnectionStringProtector.Mask;
    }

    /// <summary>加密保存默认连接串。空值和完整掩码保留原值，重复提交明文可重试数据库迁移。</summary>
    [DisableAuditing]
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    public override async Task UpdateDefaultConnectionStringAsync(Guid id, string defaultConnectionString)
    {
        await EnsureConnectionStringManagementEnabledAsync();

        var tenant = await TenantRepository.GetAsync(id);
        if (TenantConnectionStringProtector.IsMaskOrEmpty(defaultConnectionString))
        {
            return;
        }

        EnsureNoMaskLiteral(defaultConnectionString);

        var encrypted = _connectionStringProtector.Encrypt(defaultConnectionString);
        var stored = tenant.FindDefaultConnectionString();
        var changed = stored == null || _connectionStringProtector.DecryptOrPlain(stored) != defaultConnectionString;
        if (changed)
        {
            await LocalEventBus.PublishAsync(new TenantChangedEvent(tenant.Id, tenant.NormalizedName));
        }

        tenant.SetDefaultConnectionString(encrypted);
        await TenantRepository.UpdateAsync(tenant);

        await DistributedEventBus.PublishAsync(new TenantDatabaseMigrationNeededEto { TenantId = tenant.Id });
    }

    /// <summary>查询掩码连接串、功能开关和共享数据库状态。</summary>
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    public virtual async Task<TenantConnectionStringManagementDto> GetConnectionStringsAsync(Guid id)
    {
        var tenant = await TenantRepository.GetAsync(id);
        return new TenantConnectionStringManagementDto
        {
            IsManagementEnabled = await IsConnectionStringManagementEnabledAsync(),
            UseSharedDatabase = tenant.ConnectionStrings.Count == 0,
            Items = tenant.ConnectionStrings
                .Select(cs => new TenantConnectionStringItemDto
                {
                    Name = cs.Name,
                    Value = TenantConnectionStringProtector.Mask
                })
                .ToList()
        };
    }

    /// <summary>列出允许租户单独配置连接串的数据库。</summary>
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    public virtual async Task<List<string>> GetAvailableDatabasesAsync()
    {
        await EnsureConnectionStringManagementEnabledAsync();

        return GetAvailableDatabaseNames().Where(name => name != "Default").ToList();
    }

    /// <summary>全量同步租户连接串。省略已有记录会删除，空值或完整掩码保留原值，包含掩码的其他值会被拒绝。</summary>
    [DisableAuditing]
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    [OperationLog("租户管理", "更新连接串", BizNo = "{{id}}", Success = "更新了租户 {{tenant(id)}} 的数据库连接串（值不入日志）")]
    public virtual async Task UpdateConnectionStringsAsync(Guid id, UpdateTenantConnectionStringsInput input)
    {
        await EnsureConnectionStringManagementEnabledAsync();

        var tenant = await TenantRepository.GetAsync(id);
        var changed = false;

        if (input.UseSharedDatabase)
        {
            foreach (var name in tenant.ConnectionStrings.Select(x => x.Name).ToList())
            {
                tenant.RemoveConnectionString(name);
                changed = true;
            }
        }
        else
        {
            var availableNames = GetAvailableDatabaseNames();
            foreach (var item in input.Items)
            {
                if (!availableNames.Contains(item.Name))
                {
                    throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.InvalidTenantConnectionStringName)
                        .WithData("Name", item.Name);
                }

                if (TenantConnectionStringProtector.IsMaskOrEmpty(item.Value))
                {
                    continue;
                }

                EnsureNoMaskLiteral(item.Value);

                var encrypted = _connectionStringProtector.Encrypt(item.Value!);
                var storedItem = tenant.FindConnectionString(item.Name);
                if (storedItem == null || _connectionStringProtector.DecryptOrPlain(storedItem) != item.Value)
                {
                    tenant.SetConnectionString(item.Name, encrypted);
                    changed = true;
                }
            }

            var submittedNames = input.Items.Select(x => x.Name).ToList();
            foreach (var existingName in tenant.ConnectionStrings.Select(x => x.Name).ToList())
            {
                if (!submittedNames.Contains(existingName))
                {
                    tenant.RemoveConnectionString(existingName);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await LocalEventBus.PublishAsync(new TenantChangedEvent(tenant.Id, tenant.NormalizedName));
            await TenantRepository.UpdateAsync(tenant);
        }

        if (!input.UseSharedDatabase && input.Items.Any(x =>
                x.Name == "Default" && !TenantConnectionStringProtector.IsMaskOrEmpty(x.Value)))
        {
            await DistributedEventBus.PublishAsync(
                new TenantDatabaseMigrationNeededEto { TenantId = tenant.Id });
        }
    }

    /// <summary>测试租户数据库连接，不保存连接串。</summary>
    [DisableAuditing]
    [Authorize(TenantManagementPermissions.Tenants.ManageConnectionStrings)]
    public virtual async Task<CheckTenantConnectionStringResultDto> CheckConnectionStringAsync(
        Guid id,
        CheckTenantConnectionStringInput input)
    {
        await EnsureConnectionStringManagementEnabledAsync();

        await TenantRepository.GetAsync(id);

        try
        {
            await using var connection = CreateConnection(input.ConnectionString);
            await connection.OpenAsync();
            await connection.CloseAsync();
            return new CheckTenantConnectionStringResultDto { IsValid = true };
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Tenant connection string check failed. TenantId:{TenantId}", id);
            return new CheckTenantConnectionStringResultDto
            {
                IsValid = false,
                ErrorMessage = _abpAdminLocalizer["TenantConnectionStringCheckFailed"]
            };
        }
    }

    protected virtual DbConnection CreateConnection(string connectionString)
    {
        return new NpgsqlConnection(connectionString);
    }

    protected virtual List<string> GetAvailableDatabaseNames()
    {
        var names = new List<string> { "Default" };
        names.AddRange(_dbConnectionOptions.Databases.Values
            .Where(db => db.IsUsedByTenants)
            .Select(db => db.DatabaseName));
        return names;
    }

    protected virtual async Task<bool> IsConnectionStringManagementEnabledAsync()
    {
        return await SettingProvider.IsTrueAsync(AbpAdminSettings.Saas.EnableTenantBasedConnectionStringManagement);
    }

    protected virtual async Task EnsureConnectionStringManagementEnabledAsync()
    {
        if (!await IsConnectionStringManagementEnabledAsync())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.TenantConnectionStringManagementDisabled);
        }
    }

    protected static void EnsureNoMaskLiteral(string? value)
    {
        if (!TenantConnectionStringProtector.IsMaskOrEmpty(value) &&
            value!.Contains(TenantConnectionStringProtector.Mask, StringComparison.Ordinal))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.InvalidTenantConnectionStringValue);
        }
    }
}
