using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Tenants;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Menus;

public record MenuDefinition(
    string Key,
    string? ParentKey,
    MenuTypeEnum Type,
    string Title,
    string? Name,
    string? Path,
    string? Icon,
    int OrderNo,
    string? PermissionName = null,
    bool IsHide = false,
    string[]? AnyPermissionNames = null,
    bool HostOnly = false);

public interface IMenuTemplateContributor
{
    IEnumerable<MenuDefinition> GetMenus();
}

public class MenuManager : DomainService, ITransientDependency
{
    private const int TemplateVersion = 9;
    private readonly IRepository<Menu, Guid> _menuRepository;
    private readonly TenantPackageManager _packages;
    private readonly ITenantRepository _tenantRepository;
    private readonly IDataFilter _dataFilter;
    private readonly Volo.Abp.Uow.IUnitOfWorkManager _unitOfWorkManager;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly IEnumerable<IMenuTemplateContributor> _templateContributors;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, DateTime> SeededCheckCache = new();

    private static readonly TimeSpan SeededCheckCacheDuration = TimeSpan.FromMinutes(1);

    internal static void ClearSeededCheckCache(Guid tenantId)
    {
        SeededCheckCache.TryRemove(tenantId, out _);
    }

    public MenuManager(
        IRepository<Menu, Guid> menuRepository,
        TenantPackageManager packages,
        ITenantRepository tenantRepository,
        IDataFilter dataFilter,
        Volo.Abp.Uow.IUnitOfWorkManager unitOfWorkManager,
        IAbpDistributedLock distributedLock,
        IEnumerable<IMenuTemplateContributor> templateContributors)
    {
        _menuRepository = menuRepository;
        _packages = packages;
        _tenantRepository = tenantRepository;
        _dataFilter = dataFilter;
        _unitOfWorkManager = unitOfWorkManager;
        _distributedLock = distributedLock;
        _templateContributors = templateContributors;
    }

    public virtual async Task<List<Menu>> GetNavigationMenusAsync()
    {
        var tenantId = CurrentTenant.Id;
        var menus = await _menuRepository.GetListAsync(menu => menu.TenantId == tenantId);
        if (tenantId.HasValue)
        {
            menus.RemoveAll(menu => menu.IsHostOnlyTemplate() || MenuTemplateDefinition.IsHostOnlyPath(menu.Path));
        }
        return menus;
    }

    public List<MenuDefinition> GetPageDefinitions() =>
        MenuTemplateDefinition.Build(_templateContributors.SelectMany(contributor => contributor.GetMenus()));

    public virtual Task SeedHostTemplateAsync() => ApplyTemplateAsync(null);

    public virtual Task UpgradeTenantTemplateAsync(Guid tenantId) => ApplyTemplateAsync(tenantId);

    private async Task ApplyTemplateAsync(Guid? tenantId)
    {
        using (CurrentTenant.Change(tenantId))
        {
            using var transaction = _unitOfWorkManager.Current?.Options.IsTransactional == true
                ? null : _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
            await LazyServiceProvider.LazyGetRequiredService<IMenuTreeWriteLock>().AcquireAsync();
            var menus = await _menuRepository.GetListAsync(item => item.TenantId == tenantId);
            if (tenantId.HasValue && menus.Count == 0)
            {
                if (transaction != null) await transaction.CompleteAsync();
                return;
            }
            var definitions = GetPageDefinitions();
            var definitionsByKey = definitions.ToDictionary(item => item.Key);
            var previousLayouts = new Dictionary<int, Dictionary<string, MenuDefinition>>
            {
                [0] = MenuTemplateDefinition.PreviousLayout.ToDictionary(item => item.Key),
                [1] = MenuTemplateDefinition.Version1Layout.ToDictionary(item => item.Key),
                [2] = MenuTemplateDefinition.Version2Layout.ToDictionary(item => item.Key),
                [3] = MenuTemplateDefinition.Version3Layout.ToDictionary(item => item.Key),
                [4] = MenuTemplateDefinition.Version4Layout.ToDictionary(item => item.Key),
                [5] = MenuTemplateDefinition.Version5Layout.ToDictionary(item => item.Key),
                [6] = MenuTemplateDefinition.Version6Layout.ToDictionary(item => item.Key),
                [7] = MenuTemplateDefinition.Version7Layout.ToDictionary(item => item.Key),
                [8] = MenuTemplateDefinition.Version8Layout.ToDictionary(item => item.Key)
            };
            MenuDefinition? Baseline(string key, Menu menu) =>
                previousLayouts.TryGetValue(menu.GetTemplateVersion(), out var layout)
                    ? layout.GetValueOrDefault(key)
                    : definitionsByKey.GetValueOrDefault(key);
            var byPath = menus.Where(item => item.Path != null).ToDictionary(item => item.Path!);
            var byKey = menus.Where(item => item.GetTemplateKey() != null)
                .ToDictionary(item => item.GetTemplateKey()!);
            var byId = menus.ToDictionary(item => item.Id);
            var originalParentIds = menus.ToDictionary(item => item.Id, item => item.ParentId);
            var existing = new Dictionary<string, Menu>();

            foreach (var def in definitions)
            {
                if (byKey.TryGetValue(def.Key, out var menu) ||
                    def.Path != null && byPath.TryGetValue(def.Path, out menu))
                {
                    existing[def.Key] = menu;
                }
            }

            bool IsRecognized(MenuDefinition old, Menu menu) =>
                menu.GetTemplateKey() is { } storedKey ? storedKey == old.Key : menu.Name == old.Name && menu.Type == old.Type;

            var knownIds = existing.Where(pair => Baseline(pair.Key, pair.Value) is { } old && IsRecognized(old, pair.Value))
                .Select(pair => pair.Value.Id).ToHashSet();
            var customAncestorIds = menus.Where(menu => !knownIds.Contains(menu.Id))
                .SelectMany(menu => MenuTreeWalker.AncestorChainOf(byId, menu.Id) ?? [])
                .Select(item => item.Id).ToHashSet();

            bool CanMove(MenuDefinition def, MenuDefinition old, Menu menu)
            {
                if (old.ParentKey == def.ParentKey)
                {
                    return false;
                }
                var expectedOldParent = old.ParentKey == null ? null : existing.GetValueOrDefault(old.ParentKey);
                return (old.ParentKey == null || expectedOldParent != null) &&
                    originalParentIds[menu.Id] == expectedOldParent?.Id &&
                    MenuTreeWalker.AncestorChainOf(byId, menu.Id) is { } chain && chain.All(item => item.IsEnabled);
            }

            var requiredTenantCatalogs = new HashSet<string>();
            var moveKeys = new HashSet<string>();
            foreach (var def in definitions)
            {
                if (!existing.TryGetValue(def.Key, out var menu) || Baseline(def.Key, menu) is not { } old ||
                    menu.GetTemplateVersion() >= TemplateVersion || !IsRecognized(old, menu) || !CanMove(def, old, menu))
                {
                    continue;
                }
                moveKeys.Add(def.Key);
                for (var key = def.ParentKey; key != null && !existing.ContainsKey(key); key = definitionsByKey[key].ParentKey)
                {
                    requiredTenantCatalogs.Add(key);
                }
            }

            foreach (var def in definitions)
            {
                if (existing.ContainsKey(def.Key) || tenantId.HasValue &&
                    (!requiredTenantCatalogs.Contains(def.Key) || def.Type != MenuTypeEnum.Catalog || def.HostOnly))
                {
                    continue;
                }
                if (def.ParentKey != null && (!existing.TryGetValue(def.ParentKey, out var directory) ||
                    directory.Type != MenuTypeEnum.Catalog))
                {
                    Logger.LogWarning("Skipping menu template {MenuKey} because parent {ParentKey} is not a directory.",
                        def.Key, def.ParentKey);
                    continue;
                }
                var parentId = def.ParentKey != null ? existing[def.ParentKey].Id : (Guid?)null;
                var menu = new Menu(GuidGenerator.Create(), tenantId, parentId, def.Type, def.Title,
                    def.Name, def.Path, def.Icon, def.OrderNo, def.IsHide, isEnabled: true, def.PermissionName);
                menu.SetAnyPermissionNames(def.AnyPermissionNames ?? []);
                menu.SetTemplate(def.Key, TemplateVersion, def.HostOnly);
                await _menuRepository.InsertAsync(menu);
                existing.Add(def.Key, menu);
                byId.Add(menu.Id, menu);
            }

            foreach (var def in definitions)
            {
                if (!existing.TryGetValue(def.Key, out var menu) || Baseline(def.Key, menu) is not { } old ||
                    menu.GetTemplateVersion() >= TemplateVersion || !IsRecognized(old, menu))
                {
                    continue;
                }
                var parent = def.ParentKey == null ? null : existing.GetValueOrDefault(def.ParentKey);
                if (moveKeys.Contains(def.Key) && (def.ParentKey == null || parent?.Type == MenuTypeEnum.Catalog &&
                    MenuTreeWalker.AncestorChainOf(byId, parent.Id, includeSelf: true) is { } parents &&
                    parents.All(item => item.IsEnabled && item.Id != menu.Id)))
                {
                    menu.SetParent(parent?.Id);
                }
                if (menu.Title == old.Title) menu.SetTitle(def.Title);
                if (menu.Icon == old.Icon) menu.SetIcon(def.Icon);
                if (menu.OrderNo == old.OrderNo) menu.SetOrderNo(def.OrderNo);
                var preserveTenantLeaf = tenantId.HasValue && menu.Type == MenuTypeEnum.Menu &&
                    def.Key != "data-dictionary";
                if (menu.IsHide == old.IsHide && !preserveTenantLeaf &&
                    !(def.IsHide && customAncestorIds.Contains(menu.Id)))
                {
                    menu.SetVisible(!def.IsHide);
                }
                if ((!tenantId.HasValue || MenuTemplateDefinition.HasVersion3PermissionCorrection(def.Key)) &&
                    menu.PermissionName == old.PermissionName &&
                    menu.GetAnyPermissionNames().SequenceEqual(old.AnyPermissionNames ?? []))
                {
                    menu.SetPermissionName(def.PermissionName);
                    menu.SetAnyPermissionNames(def.AnyPermissionNames ?? []);
                }
                menu.SetTemplate(def.Key, TemplateVersion, def.HostOnly);
                await _menuRepository.UpdateAsync(menu);
            }
            if (transaction != null) await transaction.CompleteAsync();
        }
    }

    public virtual async Task EnsureTenantMenusAsync(Guid tenantId, HashSet<Guid>? allowedTemplateMenuIds = null)
    {
        if (CurrentTenant.Id != tenantId)
            throw new InvalidOperationException("Tenant menu initialization cannot switch tenants.");
        if (SeededCheckCache.TryGetValue(tenantId, out var until))
        {
            if (DateTime.UtcNow < until)
            {
                return;
            }

            SeededCheckCache.TryRemove(tenantId, out _);
        }

        var tenantMenuCount = await _menuRepository.CountAsync(x => true);
        if (tenantMenuCount > 0)
        {
            MarkTenantSeeded(tenantId);
            return;
        }

        await using var handle = await _distributedLock.TryAcquireAsync(
            CopyLockKey(tenantId), TimeSpan.FromSeconds(CopyLockTimeoutSeconds));
        if (handle == null)
        {
            Logger.LogWarning(
                "Timed out waiting {LockTimeoutSeconds}s for tenant {TenantId} menu copy. Retrying under the database tree lock.",
                CopyLockTimeoutSeconds, tenantId);
        }

        using var copyUow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        await InitializeTenantMenusAsync(tenantId, allowedTemplateMenuIds);
        await copyUow.CompleteAsync();
        MarkTenantSeeded(tenantId);
    }

    public async Task InitializeTenantMenusAsync(Guid tenantId, HashSet<Guid>? allowedTemplateMenuIds)
    {
        if (CurrentTenant.Id != tenantId || _unitOfWorkManager.Current?.Options.IsTransactional != true)
            throw new InvalidOperationException("Initializing menus requires the tenant's active transaction.");

        await LazyServiceProvider.LazyGetRequiredService<IMenuTreeWriteLock>().AcquireAsync();
        if (await _menuRepository.AnyAsync(item => item.TenantId == tenantId)) return;
        allowedTemplateMenuIds ??= await LoadTenantPackageMenuIdsAsync(tenantId);
        await CopyTemplateToTenantAsync(tenantId, allowedTemplateMenuIds, await GetTemplateToCopyAsync(allowedTemplateMenuIds));
    }

    /// <summary>分布式锁超时后首次复制仍由数据库结构锁保护，重置则直接失败。</summary>
    public const int CopyLockTimeoutSeconds = 10;

    public static string CopyLockKey(Guid tenantId) => $"AbpAdmin:Menu:TenantCopy:{tenantId:N}";

    private static void MarkTenantSeeded(Guid tenantId)
    {
        SeededCheckCache[tenantId] = DateTime.UtcNow + SeededCheckCacheDuration;
    }

    protected virtual async Task<HashSet<Guid>?> LoadTenantPackageMenuIdsAsync(Guid tenantId)
    {
        var tenant = await _tenantRepository.GetAsync(tenantId);
        if (!tenant.ExtraProperties.TryGetValue(AbpAdminTenantConsts.PackageIdPropertyName, out var raw))
            return null;
        if (!Guid.TryParse(raw?.ToString(), out var packageId))
            throw new BusinessException(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageNotFound);
        return await _packages.GetPackageMenuIdsAsync(packageId);
    }

    private static string ResetStamp(Tenant tenant, Guid? packageId, HashSet<Guid>? allowed,
        List<Menu> current, List<Menu> target)
    {
        static IEnumerable<object> Revisions(List<Menu> menus) =>
            menus.OrderBy(m => m.Id).Select(m => new { m.Id, m.ConcurrencyStamp });

        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            tenant.Id, tenant.ConcurrencyStamp, packageId,
            Selection = allowed?.Order(), Current = Revisions(current), Target = Revisions(target)
        })));
    }

    public async Task<(List<string> Added, List<string> Removed, string Stamp)> PreviewResetAsync(
        Tenant tenant, Guid? packageId)
    {
        if (CurrentTenant.Id != tenant.Id)
            throw new BusinessException(AbpAdminDomainErrorCodes.HostSideOnly);

        var allowed = await _packages.GetPackageMenuIdsAsync(packageId);
        var current = await _menuRepository.GetListAsync(menu => menu.TenantId == tenant.Id);
        var target = await GetTemplateToCopyAsync(allowed);

        static Dictionary<string, string> Pages(List<Menu> menus) => menus
            .Where(m => m.Type == MenuTypeEnum.Menu && !string.IsNullOrWhiteSpace(m.Path))
            .ToDictionary(m => m.Path!, m => $"{m.Title}（{m.Path}）");
        var before = Pages(current);
        var after = Pages(target);
        return (after.Keys.Except(before.Keys).Order().Select(path => after[path]).ToList(),
            before.Keys.Except(after.Keys).Order().Select(path => before[path]).ToList(),
            ResetStamp(tenant, packageId, allowed, current, target));
    }

    private async Task<List<Menu>> GetTemplateToCopyAsync(HashSet<Guid>? allowedTemplateMenuIds)
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var templateMenus = await _menuRepository.GetListAsync(x => x.TenantId == null);
            if (templateMenus.Count == 0)
            {
                if (CurrentTenant.Id != null)
                {
                    throw new BusinessException(AbpAdminDomainErrorCodes.Menus.HostTemplateMissing)
                        .WithData("TenantId", CurrentTenant.Id.Value);
                }

                await SeedHostTemplateAsync();
                templateMenus = await _menuRepository.GetListAsync(x => x.TenantId == null);
            }

            if (allowedTemplateMenuIds != null)
            {
                templateMenus = FilterWithAncestors(templateMenus, allowedTemplateMenuIds);

                if (templateMenus.Count == 0)
                {
                    throw new BusinessException(AbpAdminDomainErrorCodes.Menus.PackageMenusDangling)
                        .WithData("AllowedCount", allowedTemplateMenuIds.Count);
                }
            }

            return templateMenus;
        }
    }

    private async Task CopyTemplateToTenantAsync(Guid tenantId, HashSet<Guid>? allowedTemplateMenuIds,
        List<Menu> templateMenus)
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var idMap = new Dictionary<Guid, Guid>();
            foreach (var template in templateMenus.OrderBy(x => x.OrderNo))
            {
                idMap[template.Id] = GuidGenerator.Create();
            }

            foreach (var template in templateMenus.OrderBy(x => x.OrderNo))
            {
                var parentId = template.ParentId != null && idMap.TryGetValue(template.ParentId.Value, out var pid)
                    ? pid
                    : (Guid?)null;
                var tenantMenu = new Menu(
                    idMap[template.Id],
                    tenantId,
                    parentId,
                    template.Type,
                    template.Title,
                    template.Name,
                    template.Path,
                    template.Icon,
                    template.OrderNo,
                    template.IsHide && !(template.Type == MenuTypeEnum.Menu &&
                        allowedTemplateMenuIds?.Contains(template.Id) == true &&
                        MenuTemplateDefinition.IsEmbeddedConfigurationMenu(template.GetTemplateKey())),
                    template.IsEnabled,
                    template.PermissionName);
                tenantMenu.SetAnyPermissionNames(template.GetAnyPermissionNames());
                tenantMenu.SetButtonNames(template.GetButtonNames());
                if (template.GetTemplateKey() is { } key)
                {
                    tenantMenu.SetTemplate(key, template.GetTemplateVersion(), template.IsHostOnlyTemplate());
                }
                await _menuRepository.InsertAsync(tenantMenu);
            }

            if (_unitOfWorkManager.Current != null)
            {
                await _unitOfWorkManager.Current.SaveChangesAsync();
            }

            Logger.LogDebug(
                "Prepared {MenuCount} menu(s) from the host template for tenant {TenantId}.",
                templateMenus.Count, tenantId);
        }
    }

    public virtual async Task ResetTenantMenusAsync(Tenant tenant, Guid? packageId,
        string previewStamp)
    {
        if (CurrentTenant.Id != tenant.Id)
            throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.TenantMenuCleanupWrongTenantContext)
                .WithData("ExpectedTenantId", tenant.Id)
                .WithData("CurrentTenantId", CurrentTenant.Id?.ToString() ?? "null");
        if (_unitOfWorkManager.Current?.Options.IsTransactional != true)
            throw new InvalidOperationException("Resetting menus requires the tenant's active transaction.");

        await using var handle = await _distributedLock.TryAcquireAsync(
            CopyLockKey(tenant.Id), TimeSpan.FromSeconds(CopyLockTimeoutSeconds));
        if (handle == null)
            throw new BusinessException(ClientErrorCodes.Conflict);
        await LazyServiceProvider.LazyGetRequiredService<IMenuTreeWriteLock>().AcquireAsync();
        var allowed = await _packages.GetPackageMenuIdsAsync(packageId);
        var current = await _menuRepository.GetListAsync(menu => menu.TenantId == tenant.Id);
        var target = await GetTemplateToCopyAsync(allowed);
        if (previewStamp != ResetStamp(tenant, packageId, allowed, current, target))
            throw new BusinessException(ClientErrorCodes.Conflict);

        ClearSeededCheckCache(tenant.Id);
        await DeleteTenantMenusCoreAsync(current);
        await CopyTemplateToTenantAsync(tenant.Id, allowed, target);
    }

    public virtual async Task DeleteTenantMenusAsync(Guid tenantId)
    {
        if (CurrentTenant.Id != tenantId)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Tenants.TenantMenuCleanupWrongTenantContext)
                .WithData("ExpectedTenantId", tenantId)
                .WithData("CurrentTenantId", CurrentTenant.Id?.ToString() ?? "null");
        }

        ClearSeededCheckCache(tenantId);

        await DeleteTenantMenusCoreAsync(await _menuRepository.GetListAsync(menu => menu.TenantId == tenantId));
    }

    private async Task DeleteTenantMenusCoreAsync(List<Menu> tenantMenus)
    {
        foreach (var menu in tenantMenus)
        {
            await _menuRepository.HardDeleteAsync(menu);
        }

        if (_unitOfWorkManager.Current != null)
        {
            await _unitOfWorkManager.Current.SaveChangesAsync();
        }
    }

    private static List<Menu> FilterWithAncestors(List<Menu> templateMenus, HashSet<Guid> allowedIds)
    {
        var byId = templateMenus.ToDictionary(x => x.Id);
        var keep = new HashSet<Guid>();
        foreach (var id in allowedIds)
        {
            var chain = MenuTreeWalker.AncestorChainOf(byId, id, includeSelf: true);
            if (chain == null)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Menus.PackageMenusDangling)
                    .WithData("AllowedCount", allowedIds.Count);
            }

            foreach (var node in chain)
            {
                keep.Add(node.Id);
            }
        }

        return templateMenus.Where(x => keep.Contains(x.Id)).ToList();
    }
}
