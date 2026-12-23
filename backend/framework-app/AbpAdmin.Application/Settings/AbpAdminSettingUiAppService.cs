using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Modules;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using EasyAbp.Abp.SettingUi;
using EasyAbp.Abp.SettingUi.Authorization;
using EasyAbp.Abp.SettingUi.Dto;
using EasyAbp.Abp.SettingUi.Extensions;
using EasyAbp.Abp.SettingUi.Localization;
using EasyAbp.Abp.SettingUi.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Json;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Timing;
using Volo.Abp.Tracing;
using Volo.Abp.VirtualFileSystem;

namespace AbpAdmin.Settings;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(ISettingUiAppService), typeof(SettingUiAppService))]
[Volo.Abp.RemoteService(false)]
[Authorize(SettingUiPermissions.ShowSettingPage)]
public class AbpAdminSettingUiAppService : SettingUiAppService
{
    private readonly ISettingDefinitionManager _settingDefinitionManager;
    private readonly ISettingManager _settingManager;
    private readonly OperationLogCommitter _operationLogCommitter;
    private readonly ICorrelationIdProvider _correlationIdProvider;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AbpAdminSettingUiAppService(
        IOptions<AbpSettingUiOptions> options,
        IStringLocalizer<SettingUiResource> localizer,
        IStringLocalizerFactory factory,
        IVirtualFileProvider fileProvider,
        IJsonSerializer jsonSerializer,
        ISettingDefinitionManager settingDefinitionManager,
        ISettingManager settingManager,
        ITimezoneProvider timezoneProvider,
        ICurrentTimezoneProvider currentTimezoneProvider,
        IPermissionDefinitionManager permissionDefinitionManager,
        OperationLogCommitter operationLogCommitter,
        ICorrelationIdProvider correlationIdProvider,
        IHttpContextAccessor httpContextAccessor)
        : base(options, localizer, factory, fileProvider, jsonSerializer, settingDefinitionManager,
            settingManager, timezoneProvider, currentTimezoneProvider, permissionDefinitionManager)
    {
        _settingDefinitionManager = settingDefinitionManager;
        _settingManager = settingManager;
        _operationLogCommitter = operationLogCommitter;
        _correlationIdProvider = correlationIdProvider;
        _httpContextAccessor = httpContextAccessor;
    }

    protected override async Task<SettingInfo> CreateSettingInfoAsync(SettingDefinition settingDefinition)
    {
        var info = await base.CreateSettingInfoAsync(settingDefinition);
        info.Properties["CanWriteInCurrentScope"] = CanWriteInCurrentScope(settingDefinition);

        if (settingDefinition.IsEncrypted)
        {
            info.Value = null;
            info.Properties[SettingUiConst.Type] = AbpAdminSettingUiConsts.PasswordType;
        }

        return info;
    }

    public override async Task<List<SettingGroup>> GroupSettingDefinitionsAsync()
    {
        var groups = await base.GroupSettingDefinitionsAsync();
        foreach (var group in groups)
        {
            group.SettingInfos.RemoveAll(info => DeploymentModuleSettings.IsReserved(info.Name));
        }
        return groups.Where(group => group.SettingInfos.Count > 0).ToList();
    }

    private bool CanWriteInCurrentScope(SettingDefinition definition) =>
        definition.Providers.Count == 0 ||
        definition.Providers.Contains(TenantSettingValueProvider.ProviderName) ||
        definition.Providers.Contains(UserSettingValueProvider.ProviderName) ||
        !CurrentTenant.IsAvailable && definition.Providers.Contains(GlobalSettingValueProvider.ProviderName);

    private async Task<HashSet<string>> GetAccessibleSettingNamesAsync() =>
        (await GroupSettingDefinitionsAsync())
            .SelectMany(group => group.SettingInfos)
            .Select(info => info.Name)
            .ToHashSet(StringComparer.Ordinal);

    [Authorize(AbpAdminPermissions.SettingUi.Update)]
    public override async Task SetSettingValuesAsync(Dictionary<string, string> settingValues)
    {
        var normalized = NormalizeToFormKeys(settingValues);

        var accessible = await GetAccessibleSettingNamesAsync();
        var writable = new Dictionary<string, string>(normalized.Count);
        foreach (var (formKey, value) in normalized)
        {
            var name = ResolveSettingName(formKey);
            if (name == null || !accessible.Contains(name))
            {
                continue;
            }

            var definition = await _settingDefinitionManager.GetOrNullAsync(name);
            if (definition == null || !definition.Properties.ContainsKey(SettingUiConst.Group1) ||
                !CanWriteInCurrentScope(definition))
            {
                continue;
            }

            writable[formKey] = value;
        }

        await base.SetSettingValuesAsync(writable);

        var changedKeys = writable
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => ResolveSettingName(kv.Key))
            .Where(name => name != null)
            .Select(name => name!)
            .ToList();

        await _operationLogCommitter.WriteAsync(new OperationLogEntry
        {
            Type = "设置管理",
            SubType = "保存设置值",
            Action = "更新了系统设置",
            Extra = string.Join(", ", changedKeys),
            Success = true,
            RequestMethod = "PUT",
            RequestUrl = "/api/setting-ui/set-setting-values",
            CorrelationId = _correlationIdProvider.Get(),
            ClientIpAddress = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString(),
        });
    }

    [Authorize(AbpAdminPermissions.SettingUi.Update)]
    public override async Task ResetSettingValuesAsync(List<string> settingNames)
    {
        var accessible = await GetAccessibleSettingNamesAsync();
        var processed = new List<string>();

        foreach (var settingName in settingNames)
        {
            var definition = await _settingDefinitionManager.GetOrNullAsync(settingName);
            if (definition == null || !accessible.Contains(settingName) || !CanWriteInCurrentScope(definition))
            {
                continue;
            }

            if (!definition.Properties.ContainsKey(SettingUiConst.Group1))
            {
                continue;
            }

            processed.Add(definition.Name);

            bool Allows(string provider) =>
                definition.Providers.Count == 0 || definition.Providers.Contains(provider);

            if (CurrentUser.IsAuthenticated && Allows(UserSettingValueProvider.ProviderName))
            {
                await _settingManager.SetAsync(
                    definition.Name, null, UserSettingValueProvider.ProviderName, CurrentUser.Id!.ToString());
            }

            if (CurrentTenant.IsAvailable && Allows(TenantSettingValueProvider.ProviderName))
            {
                await _settingManager.SetAsync(
                    definition.Name, null, TenantSettingValueProvider.ProviderName, CurrentTenant.Id!.ToString());
            }

            if (!CurrentTenant.IsAvailable)
            {
                if (Allows(TenantSettingValueProvider.ProviderName))
                {
                    await _settingManager.SetAsync(
                        definition.Name, null, TenantSettingValueProvider.ProviderName, null);
                }

                if (Allows(GlobalSettingValueProvider.ProviderName))
                {
                    await _settingManager.SetGlobalAsync(definition.Name, definition.DefaultValue);
                }
            }
        }

        await _operationLogCommitter.WriteAsync(new OperationLogEntry
        {
            Type = "设置管理",
            SubType = "重置设置值",
            Action = "重置了系统设置",
            Extra = string.Join(", ", processed),
            Success = true,
            RequestMethod = "PUT",
            RequestUrl = "/api/setting-ui/reset-setting-values",
            CorrelationId = _correlationIdProvider.Get(),
            ClientIpAddress = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString(),
        });
    }

    private static string? ResolveSettingName(string formKey)
    {
        var pascalCase = formKey.ToPascalCase();
        if (!pascalCase.StartsWith(SettingUiConst.FormNamePrefix))
        {
            return null;
        }

        return pascalCase.RemovePreFix(SettingUiConst.FormNamePrefix).UnderscoreToDot();
    }

    private static Dictionary<string, string> NormalizeToFormKeys(Dictionary<string, string> settingValues)
    {
        var normalized = new Dictionary<string, string>(settingValues.Count);
        foreach (var (key, value) in settingValues)
        {
            if (key.ToPascalCase().StartsWith(SettingUiConst.FormNamePrefix))
            {
                normalized[key] = value;
                continue;
            }

            var segments = key.Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.ToPascalCase());
            normalized[SettingUiConst.FormNamePrefix + string.Join("_", segments)] = value;
        }

        return normalized;
    }

    protected override Task SetSettingAsync(SettingDefinition setting, string value)
    {
        if (setting.IsEncrypted && string.IsNullOrEmpty(value))
        {
            return Task.CompletedTask;
        }

        if (CurrentTenant.IsAvailable && setting.Providers.Contains(GlobalSettingValueProvider.ProviderName) &&
            !setting.Providers.Contains(UserSettingValueProvider.ProviderName))
        {
            return _settingManager.SetForCurrentTenantAsync(setting.Name, value);
        }

        return base.SetSettingAsync(setting, value);
    }
}
