using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace AbpAdmin.Monitoring;

public class FrontendContractSnapshotTests
{
    private static readonly string SnapshotPath = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "Contracts", "Snapshots",
        "frontend-contract-shapes.json");

    private static readonly Type[] SeedTypes =
    {
        typeof(AbpAdmin.Grids.GridQueryInput),
        typeof(AbpAdmin.ScheduledJobs.ScheduledJobDto),
        typeof(AbpAdmin.ScheduledJobs.CreateScheduledJobDto),
        typeof(AbpAdmin.ScheduledJobs.UpdateScheduledJobDto),
        typeof(AbpAdmin.ScheduledJobs.ScheduledJobExecutionDto),
        typeof(AbpAdmin.ScheduledJobs.ScheduledJobTypeDto),
        typeof(AbpAdmin.ScheduledJobs.CronPreviewDto),
        typeof(ServerMonitorDto),
        typeof(RuntimeInfoDto),
        typeof(CacheMonitorInfoDto),
        typeof(CacheSetValueInput),
        typeof(CacheRefreshInput),
        typeof(CacheValueDto),
        typeof(AbpAdmin.VirtualFileExplorer.VirtualFileItemDto),
        typeof(AbpAdmin.VirtualFileExplorer.VirtualFileContentDto),
        typeof(AbpAdmin.AuditLogs.RestoreEntityChangeInput),
        typeof(AbpAdmin.AuditLogs.EntityRestoreResultDto),
        typeof(AbpAdmin.Identity.DynamicSearchFieldDto),
        typeof(AbpAdmin.Account.LoginMethodsDto),
        typeof(AbpAdmin.Identity.RoleUsageDto),
        typeof(AbpAdmin.Identity.RoleHolderDto),
        typeof(AbpAdmin.Identity.RolePermissionListResultDto),
        typeof(AbpAdmin.Identity.UpdateRolePermissionsDto),
        typeof(AbpAdmin.Identity.IdentityUserSearchItemDto),
        typeof(AbpAdmin.Identity.IdentityUserGridRowDto),
        typeof(AbpAdmin.Identity.UserExportFileDto),
        typeof(AbpAdmin.Identity.OrganizationUnitUserDto),
        typeof(AbpAdmin.DataScopes.RoleDataScopeDto),
        typeof(AbpAdmin.DataScopes.CreateUpdateRoleDataScopeDto),
        typeof(AbpAdmin.OpenIddict.OpenIddictTokenDto),
        typeof(AbpAdmin.OpenIddict.OpenIddictAuthorizationDto),
        typeof(AbpAdmin.Identity.ChangeEmployeeAccessInput),
        typeof(AbpAdmin.Tenants.CreateTenantWithOptionsDto),
        typeof(AbpAdmin.Tenants.UpdateTenantSubscriptionDto),
        typeof(AbpAdmin.Tenants.PreviewTenantPackageDto),
        typeof(AbpAdmin.Tenants.ApplyTenantPackageDto),
        typeof(AbpAdmin.Tenants.TenantPackagePreviewDto),
        typeof(AbpAdmin.Notifications.NotificationAudienceInput),
        typeof(AbpAdmin.Notifications.NotificationAudienceDto),
        typeof(AbpAdmin.Identity.EmployeeDepartmentDto),
        typeof(AbpAdmin.Identity.CreateUserWithNicknameDto),
        typeof(AbpAdmin.Identity.UpdateEmployeeWithDepartmentsDto),
        typeof(AbpAdmin.Identity.MemberRowDto),
        typeof(AbpAdmin.Identity.ChangeMemberStatusInput),
        typeof(AbpAdmin.Identity.UnlinkMemberInput),
        typeof(AbpAdmin.Identity.MyMembershipDto),
        typeof(AbpAdmin.Identity.ConnectMemberInput),
        typeof(AbpAdmin.Menus.MenuTreeDto),
        typeof(AbpAdmin.Menus.MenuButtonsUpdateDto),
        typeof(AbpAdmin.Menus.PermissionOptionDto),
        typeof(AbpAdmin.BackgroundJobs.BackgroundJobDto),
        typeof(AbpAdmin.ClientErrors.ClientFailureDto),
        typeof(AbpAdmin.Collection.Contracts.CollectionPaymentListInput),
        typeof(AbpAdmin.Collection.Contracts.CollectionPaymentAdminDto),
        typeof(AbpAdmin.Collection.Contracts.CollectionRefundDto),
        typeof(AbpAdmin.Collection.Contracts.RequestCollectionRefundInput),
        typeof(AbpAdmin.Collection.Contracts.CollectionBalanceAdjustmentDto),
        typeof(AbpAdmin.Collection.Contracts.CreateCollectionBalanceAdjustmentInput),
        typeof(AbpAdmin.Collection.Contracts.RejectCollectionBalanceAdjustmentInput),
        typeof(AbpAdmin.Collection.Contracts.CollectionBalanceAdjustmentListInput),
        typeof(AbpAdmin.Collection.Services.CollectionNetworkSummaryDto),
        typeof(AbpAdmin.Collection.Services.BalanceTxnDto),
        typeof(AbpAdmin.Collection.Services.MemberBalanceAccountDto),
        typeof(AbpAdmin.Collection.Services.MemberBalanceGridRowDto),
        typeof(AbpAdmin.Collection.Services.MemberBalancesDto),
        typeof(AbpAdmin.Collection.Services.DepositOrderListDto),
        typeof(AbpAdmin.Collection.Services.WithdrawOrderDto),
        typeof(AbpAdmin.Collection.Services.VaultCheckListDto),
        typeof(AbpAdmin.Collection.Services.VaultCheckLatestDto),
        typeof(AbpAdmin.Collection.Contracts.ChainVaultCheckEto),
        typeof(AbpAdmin.Collection.Services.CollectionWalletStatusDto),
        typeof(AbpAdmin.Collection.Services.NetworkStatusDto),
        typeof(AbpAdmin.Collection.Services.ConfigureNetworkInput),
        typeof(AbpAdmin.Collection.Services.AddNetworkApiKeyInput),
        typeof(AbpAdmin.Collection.Services.ConfigureAnkrInput),
        typeof(AbpAdmin.Collection.Services.AnkrSettingsDto),
        typeof(AbpAdmin.Collection.Services.AnkrBalanceDto),
        typeof(AbpAdmin.Collection.Services.TestNodeCredentialInput),
        typeof(AbpAdmin.Collection.Services.TestNodeCredentialDto),
        typeof(AbpAdmin.Collection.Services.ConfigureTransactionRpcInput),
        typeof(AbpAdmin.Collection.Services.TransactionRpcDto),
        typeof(AbpAdmin.Collection.Services.ScanProvidersDto),
        typeof(AbpAdmin.Collection.Services.SaveScanProviderInput),
        typeof(AbpAdmin.Collection.Services.ReorderScanProvidersInput),
        typeof(AbpAdmin.Collection.Services.TestScanProviderInput),
        typeof(AbpAdmin.Collection.Services.TestScanBalanceInput),
        typeof(AbpAdmin.Collection.Services.ScanProviderTestDto),
        typeof(AbpAdmin.Collection.Services.ScanDashboardBalanceDto),
        typeof(AbpAdmin.Collection.Contracts.ChainRuntimeSettingsDto),
        typeof(AbpAdmin.Collection.Services.SetWithdrawVaultInput),
        typeof(AbpAdmin.Collection.Services.ImportLegacyWalletInput),
        typeof(AbpAdmin.Collection.Services.ImportLegacyWalletResultDto),
        typeof(AbpAdmin.Ledger.Services.Dtos.FinVoucherListInput),
        typeof(AbpAdmin.Ledger.Services.Dtos.FinVoucherDto),
        typeof(AbpAdmin.Ledger.Services.Dtos.FinManualAdjustDto),
        typeof(AbpAdmin.Ledger.Services.FinLedgerAppService.BalanceGridRow),
        typeof(AbpAdmin.Ledger.Services.Dtos.FinEntryDto),
    };

    private static readonly NullabilityInfoContext NullabilityCtx = new();

    private static readonly Dictionary<string, string> PrimitiveNames = new()
    {
        ["String"] = "string",
        ["Int32"] = "int",
        ["Int64"] = "long",
        ["Int16"] = "short",
        ["Byte"] = "byte",
        ["Boolean"] = "bool",
        ["Double"] = "double",
        ["Single"] = "float",
        ["Decimal"] = "decimal",
    };

    [Fact]
    public void Frontend_consumed_contract_shapes_should_match_snapshot()
    {
        var shapes = SnapshotShapes(SeedTypes);
        var json = JsonSerializer.Serialize(shapes, new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,

            NewLine = "\n",
        });

        if (Environment.GetEnvironmentVariable("FRONTEND_CONTRACT_SNAPSHOT_UPDATE") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SnapshotPath)!);
            File.WriteAllText(SnapshotPath, json, new UTF8Encoding(false));
            return;
        }

        if (!File.Exists(SnapshotPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SnapshotPath)!);
            File.WriteAllText(SnapshotPath, json, new UTF8Encoding(false));
            Assert.Fail(
                "快照不存在，已按当前契约生成。请重跑本测试确认通过，"
                + "并把 frontend-contract-shapes.json 一并提交。");
        }

        var expected = File.ReadAllText(SnapshotPath).Replace("\r\n", "\n");
        if (expected != json)
        {
            Assert.Fail(
                "前端消费的契约 DTO 形状与快照不一致（改名/改类型/可空性变化）。"
                + "请确认这是有意的契约变更，同步 web/src/abp 手写镜像"
                + "（C# 的 T? ⇔ TS 的 T | null），"
                + "再以 FRONTEND_CONTRACT_SNAPSHOT_UPDATE=1 重跑本测试刷新快照并一并提交。");
        }
    }

    private static SortedDictionary<string, object> SnapshotShapes(Type[] seeds)
    {
        var contractsAssemblies = seeds.Select(type => type.Assembly).ToHashSet();
        var pending = new Queue<Type>(seeds);
        var shapes = new SortedDictionary<string, object>();

        while (pending.Count > 0)
        {
            var type = pending.Dequeue();
            var key = type.FullName!;
            if (shapes.ContainsKey(key))
            {
                continue;
            }

            if (type.IsEnum)
            {
                shapes[key] = new Dictionary<string, object>
                {
                    ["kind"] = "enum",
                    ["members"] = Enum.GetNames(type),
                };
                continue;
            }

            var properties = new SortedDictionary<string, object>();
            foreach (var property in type
                         .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                properties[property.Name] = new Dictionary<string, object>
                {
                    ["type"] = DescribeType(property.PropertyType),
                    ["nullable"] = IsNullable(property),
                };
                foreach (var nested in ContractTypesOf(property.PropertyType, contractsAssemblies))
                {
                    pending.Enqueue(nested);
                }
            }

            shapes[key] = new Dictionary<string, object>
            {
                ["kind"] = "dto",
                ["properties"] = properties,
            };
        }

        return shapes;
    }

    private static IEnumerable<Type> ContractTypesOf(Type type, IReadOnlySet<Assembly> contractsAssemblies)
    {
        if (type.IsArray)
        {
            return ContractTypesOf(type.GetElementType()!, contractsAssemblies);
        }

        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return ContractTypesOf(underlying, contractsAssemblies);
        }

        if (!type.IsGenericType)
        {
            return contractsAssemblies.Contains(type.Assembly) && (type.IsClass || type.IsEnum)
                ? new[] { type }
                : Array.Empty<Type>();
        }

        return type.GetGenericArguments()
            .SelectMany(arg => ContractTypesOf(arg, contractsAssemblies));
    }

    private static bool IsNullable(PropertyInfo property)
    {
        var type = property.PropertyType;
        if (Nullable.GetUnderlyingType(type) != null)
        {
            return true;
        }

        if (type.IsValueType)
        {
            return false;
        }

        return NullabilityCtx.Create(property).WriteState == NullabilityState.Nullable;
    }

    private static string DescribeType(Type type)
    {
        if (type.IsArray)
        {
            return DescribeType(type.GetElementType()!) + "[]";
        }

        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return DescribeType(underlying) + "?";
        }

        if (type.IsGenericType)
        {
            var args = string.Join(
                ", ",
                type.GetGenericArguments().Select(DescribeType));
            return $"{type.Name.Split('`')[0]}<{args}>";
        }

        if (PrimitiveNames.TryGetValue(type.Name, out var alias))
        {
            return alias;
        }

        return type.Name;
    }
}
