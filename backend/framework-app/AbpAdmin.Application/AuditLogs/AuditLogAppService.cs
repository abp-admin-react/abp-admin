using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq.Dynamic.Core;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.IpRegions;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AuditLogging;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Users;
using Volo.Abp;

namespace AbpAdmin.AuditLogs;

/// <summary>查询审计日志和管理错误处理状态。</summary>
[Authorize(AbpAdminPermissions.AuditLogs.Default)]
public class AuditLogAppService : AbpAdminAppService, IAuditLogAppService
{
    private static readonly string[] SortableFields =
    [
        nameof(AuditLog.ExecutionTime),
        nameof(AuditLog.ExecutionDuration),
        nameof(AuditLog.UserName),
        nameof(AuditLog.HttpStatusCode),
    ];

    private static readonly string[] EntityChangeSortableFields =
    [
        nameof(EntityChange.ChangeTime),
    ];

    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IAuditLogHandledColumnQueries _handledColumnQueries;
    private readonly IAuditLogEntityChangeQueries _entityChangeQueries;
    private readonly IIpLocationResolver _ipLocationResolver;
    private readonly IBackgroundJobManager _backgroundJobManager;

    public AuditLogAppService(
        IAuditLogRepository auditLogRepository,
        IAuditLogHandledColumnQueries handledColumnQueries,
        IAuditLogEntityChangeQueries entityChangeQueries,
        IIpLocationResolver ipLocationResolver,
        IBackgroundJobManager backgroundJobManager)
    {
        _auditLogRepository = auditLogRepository;
        _handledColumnQueries = handledColumnQueries;
        _entityChangeQueries = entityChangeQueries;
        _ipLocationResolver = ipLocationResolver;
        _backgroundJobManager = backgroundJobManager;
    }

    private async Task CheckChangeHistoryPermissionAsync(string entityTypeFullName)
    {
        var permissionChecker = LazyServiceProvider.LazyGetRequiredService<IPermissionChecker>();
        var specific = AbpAdminPermissions.AuditLogging.ViewChangeHistory(entityTypeFullName);
        if (await permissionChecker.IsGrantedAsync(specific) == false)
        {
            await AuthorizationService.CheckAsync(AbpAdminPermissions.AuditLogs.Default);
        }
    }

    [HttpPost("/api/app/audit-log/query-history")]
    public virtual async Task<PagedResultDto<EntityChangeHistoryDto>> QueryHistoryAsync(string entityTypeFullName, string entityId, GridQueryInput input)
    {
        await CheckChangeHistoryPermissionAsync(entityTypeFullName);
        var logs = await _auditLogRepository.GetQueryableAsync();
        var rows = from log in logs
                   from change in log.EntityChanges
                   where change.EntityId == entityId && change.EntityTypeFullName == entityTypeFullName
                   select new EntityChangeHistoryDto
                   {
                       Id = change.Id, AuditLogId = log.Id, UserName = log.UserName,
                       EntityId = change.EntityId, EntityTypeFullName = change.EntityTypeFullName,
                       ChangeTime = change.ChangeTime, ChangeType = (byte)change.ChangeType,
                       PropertyChanges = change.PropertyChanges.Select(p => new EntityPropertyChangeDto
                       {
                           PropertyName = p.PropertyName, OriginalValue = p.OriginalValue, NewValue = p.NewValue
                       }).ToList()
                   };
        var grid = new GridQueryDefinition<EntityChangeHistoryDto>()
            .Field("changeTime", x => x.ChangeTime)
            .Field("changeType", x => (int)x.ChangeType)
            .SearchableField("userName", x => x.UserName);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "changeTime", true, x => x.Id, x => x);
        return new(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<AuditLogDto>> QueryAsync(GridQueryInput input)
    {
        var query = await _auditLogRepository.GetQueryableAsync();
        var grid = AuditLogQueryExtensions.Grid(_handledColumnQueries, query);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "executionTime", true, x => x.Id, x => Map(x));
        return await WithDetailsAsync(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<AuditLogDto>> GetListAsync(GetAuditLogListInput input)
    {
        ValidateSorting(input.Sorting, SortableFields);

        List<AuditLog> items;
        long count;
        if (input.UnhandledErrorOnly == true)
        {
            var repository = LazyServiceProvider.LazyGetRequiredService<IRepository<AuditLog, Guid>>();
            var queryable = (await repository.GetQueryableAsync())
                .ApplyUnhandledErrorFilters(input, _handledColumnQueries);

            count = await AsyncExecuter.CountAsync(queryable);
            items = await AsyncExecuter.ToListAsync(queryable
                .OrderBy(string.IsNullOrWhiteSpace(input.Sorting) ? "ExecutionTime desc" : input.Sorting)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));
        }
        else
        {
            count = await _auditLogRepository.GetCountByInputAsync(input);
            items = await _auditLogRepository.GetListByInputAsync(
                input, input.MaxResultCount, input.SkipCount);
        }

        return await WithDetailsAsync(count, items.Select(x => Map(x)).ToList());
    }

    private async Task<PagedResultDto<AuditLogDto>> WithDetailsAsync(long count, List<AuditLogDto> dtos)
    {
        await AttachHandledStatesAsync(dtos);

        var locationMap = await _ipLocationResolver.ResolveManyAsync(dtos.Select(x => x.ClientIpAddress));
        foreach (var dto in dtos)
        {
            if (dto.ClientIpAddress != null && locationMap.TryGetValue(dto.ClientIpAddress, out var location))
            {
                dto.IpLocation = location;
            }
        }

        return new PagedResultDto<AuditLogDto>(count, dtos);
    }

    /// <summary>查询单条审计日志、操作及实体变更明细、处理状态和 IP 归属地。</summary>
    public virtual async Task<AuditLogDto> GetAsync(Guid id)
    {
        var log = await _auditLogRepository.GetAsync(id, includeDetails: true);
        var dto = Map(log, true);
        await AttachHandledStatesAsync([dto]);
        if (dto.ClientIpAddress != null
            && (await _ipLocationResolver.ResolveManyAsync([dto.ClientIpAddress])).TryGetValue(dto.ClientIpAddress, out var location))
        {
            dto.IpLocation = location;
        }

        return dto;
    }

    /// <summary>标记审计日志为已处理。重复标记以最后一次写入的处理人、时间和备注为准。</summary>
    [Authorize(AbpAdminPermissions.AuditLogs.HandleErrors)]
    [OperationLog("审计日志", "标记已处理", BizNo = "{{id}}", Success = "标记审计日志 {{id}} 为已处理")]
    public virtual async Task MarkHandledAsync(Guid id, MarkAuditLogHandledInput input)
    {
        Check.Length(input?.Note, nameof(input.Note), AuditLogHandleConsts.MaxNoteLength);
        Check.Length(CurrentUser.UserName, nameof(CurrentUser.UserName), AuditLogHandleConsts.MaxHandledByNameLength);

        await RetryOnConcurrency(async () =>
        {
            var log = await _auditLogRepository.GetAsync(id);
            log.SetProperty(AuditLogHandleConsts.HandledAtPropertyName, Clock.Now);
            log.SetProperty(AuditLogHandleConsts.HandledByUserIdPropertyName, CurrentUser.GetId());
            log.SetProperty(AuditLogHandleConsts.HandledByNamePropertyName, CurrentUser.UserName);
            log.SetProperty(AuditLogHandleConsts.HandledNotePropertyName, input?.Note);
            await _auditLogRepository.UpdateAsync(log, autoSave: true);
        });
    }

    /// <summary>取消处理标记。记录不存在或尚未标记时也视为成功。</summary>
    [Authorize(AbpAdminPermissions.AuditLogs.HandleErrors)]
    [OperationLog("审计日志", "取消已处理", BizNo = "{{id}}", Success = "取消了审计日志 {{id}} 的已处理标记")]
    public virtual async Task UnmarkHandledAsync(Guid id)
    {
        var log = await _auditLogRepository.FindAsync(id);
        if (log == null
            || log.GetProperty<DateTime?>(AuditLogHandleConsts.HandledAtPropertyName) == null)
        {
            return;
        }

        await RetryOnConcurrency(async () =>
        {
            var current = await _auditLogRepository.GetAsync(id);
            current.SetProperty(AuditLogHandleConsts.HandledAtPropertyName, null);
            current.SetProperty(AuditLogHandleConsts.HandledByUserIdPropertyName, null);
            current.SetProperty(AuditLogHandleConsts.HandledByNamePropertyName, null);
            current.SetProperty(AuditLogHandleConsts.HandledNotePropertyName, null);
            await _auditLogRepository.UpdateAsync(current, autoSave: true);
        });
    }

    private async Task RetryOnConcurrency(Func<Task> action)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using (var uow = UnitOfWorkManager.Begin(
                           new Volo.Abp.Uow.AbpUnitOfWorkOptions(),
                           requiresNew: true))
                {
                    await action();
                    await uow.CompleteAsync();
                }

                return;
            }
            catch (AbpDbConcurrencyException) when (attempt < maxAttempts)
            {
            }
        }
    }

    private async Task AttachHandledStatesAsync(List<AuditLogDto> dtos)
    {
        if (dtos.Count == 0)
        {
            return;
        }

        var states = await _handledColumnQueries.GetStatesAsync(dtos.Select(x => x.Id).ToList());
        var stateMap = states.ToDictionary(x => x.AuditLogId);
        foreach (var dto in dtos)
        {
            if (stateMap.TryGetValue(dto.Id, out var state))
            {
                dto.IsHandled = state.IsHandled;
                dto.HandledAt = state.HandledAt;
                dto.HandledBy = state.HandledByName;
                dto.HandleNote = state.HandledNote;
            }
        }
    }

    /// <summary>后台导出审计日志，完成后发送邮件通知。</summary>
    [Authorize(AbpAdminPermissions.AuditLogs.Export)]
    [OperationRateLimiting(OperationRateLimitingPolicyNames.AuditLogExport)]
    public virtual async Task<AuditLogExportResultDto> EnqueueExportAsync(GetAuditLogListInput input)
    {
        await _backgroundJobManager.EnqueueAsync(
            new AuditLogExportJobArgs
            {
                TenantId = CurrentTenant.Id,
                UserId = CurrentUser.GetId(),
                Email = CurrentUser.Email ?? string.Empty,
                Filter = input
            });
        return AuditLogExportResultDto.Queued();
    }

    /// <summary>
    /// 单实体完整变更历史。优先用实体级权限，未定义或未授予时回退到 AbpAdmin.AuditLogs。
    /// </summary>
    public virtual async Task<PagedResultDto<EntityChangeHistoryDto>> GetEntityChangeHistoryAsync(
        GetEntityChangeHistoryInput input)
    {
        await CheckChangeHistoryPermissionAsync(input.EntityTypeFullName);

        ValidateSorting(input.Sorting, EntityChangeSortableFields);

        var count = await _auditLogRepository.GetEntityChangeCountAsync(
            entityId: input.EntityId,
            entityTypeFullName: input.EntityTypeFullName);

        var items = await _auditLogRepository.GetEntityChangeListAsync(
            sorting: input.Sorting ?? "ChangeTime DESC",
            maxResultCount: input.MaxResultCount,
            skipCount: input.SkipCount,
            entityId: input.EntityId,
            entityTypeFullName: input.EntityTypeFullName,
            includeDetails: true);

        var auditLogIds = items.Select(x => x.AuditLogId).Distinct().ToList();
        Dictionary<Guid, string?> usernameMap = auditLogIds.Count == 0
            ? new()
            : (await _auditLogRepository.GetListAsync(x => auditLogIds.Contains(x.Id)))
                .ToDictionary(x => x.Id, x => (string?)x.UserName);

        var dtos = items.Select(x => new EntityChangeHistoryDto
        {
            Id = x.Id,
            AuditLogId = x.AuditLogId,
            ChangeTime = x.ChangeTime,
            ChangeType = (byte)x.ChangeType,
            EntityTypeFullName = x.EntityTypeFullName,
            EntityId = x.EntityId,
            UserName = usernameMap.GetValueOrDefault(x.AuditLogId),
            PropertyChanges = MapPropertyChanges(x)
        }).ToList();

        return new PagedResultDto<EntityChangeHistoryDto>(count, dtos);
    }

    /// <summary>用修改记录中的原值恢复白名单实体。跳过敏感、不可写或无法还原的属性，全部跳过时拒绝保存。</summary>
    [Authorize(AbpAdminPermissions.AuditLogs.Restore)]
    [OperationLog("审计日志", "回滚实体变更", BizNo = "{{input.entityId}}", Success = "回滚了 {{input.entityChangeId}}")]
    public virtual async Task<EntityRestoreResultDto> RestoreEntityChangeAsync(RestoreEntityChangeInput input)
    {
        if (!AuditLoggingEntityTypes.ChangeHistoryEnabled.Contains(input.EntityTypeFullName))
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreEntityTypeNotAllowed", input.EntityTypeFullName],
                code: AbpAdminDomainErrorCodes.EntityRestore.EntityTypeNotAllowed);
        }

        var change = await _entityChangeQueries.FindWithPropertiesAsync(input.EntityChangeId)
            ?? throw new UserFriendlyException(
                L["AbpAdmin:EntityChangeNotFound", input.EntityChangeId],
                code: AbpAdminDomainErrorCodes.EntityChange.NotFound);

        if (change.EntityId != input.EntityId || change.EntityTypeFullName != input.EntityTypeFullName)
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityChangeEntityMismatch"],
                code: AbpAdminDomainErrorCodes.EntityChange.EntityMismatch);
        }

        if (change.ChangeType != EntityChangeType.Updated)
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreOnlyUpdated"],
                code: AbpAdminDomainErrorCodes.EntityRestore.OnlyUpdated);
        }

        var entityType = ResolveEntityType(change.EntityTypeFullName)
            ?? throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreEntityTypeNotResolvable", change.EntityTypeFullName],
                code: AbpAdminDomainErrorCodes.EntityRestore.EntityTypeNotResolvable);

        if (!typeof(IEntity<Guid>).IsAssignableFrom(entityType))
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreOnlyGuidKeyed", change.EntityTypeFullName],
                code: AbpAdminDomainErrorCodes.EntityRestore.OnlyGuidKeyed);
        }

        if (!Guid.TryParse(change.EntityId, out var entityId))
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreInvalidEntityId", change.EntityId],
                code: AbpAdminDomainErrorCodes.EntityRestore.InvalidEntityId);
        }

        var outcome = await ApplyRestoreAsync(entityType, entityId, change.PropertyChanges.ToList());

        return new EntityRestoreResultDto
        {
            EntityChangeId = change.Id,
            EntityTypeFullName = change.EntityTypeFullName,
            EntityId = change.EntityId,
            RestoredProperties = outcome.RestoredProperties,
            SkippedProperties = outcome.SkippedProperties
                .Select(x => new EntityRestoreSkippedPropertyDto { PropertyName = x.PropertyName, Reason = x.Reason })
                .ToList()
        };
    }

    private static readonly ConcurrentDictionary<string, Type> EntityTypeCache = new();

    private static Type? ResolveEntityType(string typeFullName)
    {
        if (EntityTypeCache.TryGetValue(typeFullName, out var cached))
        {
            return cached;
        }

        var resolved = Type.GetType(typeFullName, throwOnError: false, ignoreCase: false);
        if (resolved == null)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic)
                {
                    continue;
                }

                resolved = assembly.GetType(typeFullName, throwOnError: false, ignoreCase: false);
                if (resolved != null)
                {
                    break;
                }
            }
        }

        if (resolved != null)
        {
            EntityTypeCache[typeFullName] = resolved;
        }

        return resolved;
    }

    private sealed record RestoreOutcome(
        List<string> RestoredProperties,
        List<(string PropertyName, string Reason)> SkippedProperties);

    private async Task<RestoreOutcome> ApplyRestoreAsync(Type entityType, Guid entityId, List<EntityPropertyChange> propertyChanges)
    {
        var applyMethod = typeof(AuditLogAppService)
            .GetMethod(nameof(ApplyRestoreCoreAsync), BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("ApplyRestoreCoreAsync reflection lookup failed");
        var closedMethod = applyMethod.MakeGenericMethod(entityType);
        var outcome = (Task<RestoreOutcome>)closedMethod.Invoke(this, [entityId, propertyChanges])!;
        return await outcome;
    }

    private async Task<RestoreOutcome> ApplyRestoreCoreAsync<TEntity>(Guid entityId, List<EntityPropertyChange> propertyChanges)
        where TEntity : class, IEntity<Guid>
    {
        IRepository<TEntity, Guid> repository;
        TEntity entity;
        try
        {
            repository = LazyServiceProvider.LazyGetRequiredService<IRepository<TEntity, Guid>>();
            entity = await repository.FindAsync(entityId)
                ?? throw new UserFriendlyException(
                    L["AbpAdmin:EntityRestoreEntityNotFound", entityId],
                    code: AbpAdminDomainErrorCodes.EntityRestore.EntityNotFound);
        }
        catch (Exception ex) when (ex is not UserFriendlyException
            && (ex is AbpException || ex is System.Data.DataException))
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreUpdateFailed", ex.Message],
                code: AbpAdminDomainErrorCodes.EntityRestore.UpdateFailed,
                innerException: ex);
        }

        var restored = new List<string>();
        var skipped = new List<(string PropertyName, string Reason)>();

        foreach (var propertyChange in propertyChanges)
        {
            if (propertyChange.PropertyName == nameof(IHasConcurrencyStamp.ConcurrencyStamp))
            {
                skipped.Add((propertyChange.PropertyName, L["AbpAdmin:EntityRestoreSkippedConcurrencyStamp"].Value));
                continue;
            }

            if (SensitiveEntityProperties.Names.Contains(propertyChange.PropertyName))
            {
                skipped.Add((propertyChange.PropertyName, L["AbpAdmin:EntityRestoreSkippedSensitive"].Value));
                continue;
            }

            var property = FindProperty(typeof(TEntity), propertyChange.PropertyName);
            if (property == null)
            {
                skipped.Add((propertyChange.PropertyName, L["AbpAdmin:EntityRestoreSkippedPropertyMissing"].Value));
                continue;
            }

            if (!property.CanWrite)
            {
                skipped.Add((propertyChange.PropertyName, L["AbpAdmin:EntityRestoreSkippedPropertyNotWritable"].Value));
                continue;
            }

            if (IsObjectTypedProperty(property.PropertyType))
            {
                skipped.Add((propertyChange.PropertyName, L["AbpAdmin:EntityRestoreSkippedObjectValue"].Value));
                continue;
            }

            if (!TryConvertOriginalValue(propertyChange.OriginalValue, property.PropertyType, out var value, out var reason))
            {
                skipped.Add((propertyChange.PropertyName, reason!));
                continue;
            }

            property.SetValue(entity, value);
            restored.Add(propertyChange.PropertyName);
        }

        if (restored.Count == 0)
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreNothingToRestore"],
                code: AbpAdminDomainErrorCodes.EntityRestore.NothingToRestore);
        }

        try
        {
            await repository.UpdateAsync(entity);
        }
        catch (System.Data.DataException ex)
        {
            throw new UserFriendlyException(
                L["AbpAdmin:EntityRestoreUpdateFailed", ex.Message],
                code: AbpAdminDomainErrorCodes.EntityRestore.UpdateFailed,
                innerException: ex);
        }

        return new RestoreOutcome(restored, skipped);
    }

    private static bool IsObjectTypedProperty(Type propertyType)
    {
        if (propertyType == typeof(object))
        {
            return true;
        }

        if (!propertyType.IsGenericType)
        {
            return false;
        }

        var genericDef = propertyType.GetGenericTypeDefinition();
        var args = propertyType.GetGenericArguments();
        return (genericDef == typeof(Dictionary<,>) || genericDef == typeof(KeyValuePair<,>))
            && args.Any(a => a == typeof(object));
    }

    private static PropertyInfo? FindProperty(Type type, string propertyName)
    {
        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
        {
            var property = current.GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (property != null)
            {
                return property;
            }
        }

        return null;
    }

    private bool TryConvertOriginalValue(string? storedValue, Type targetType, out object? value, out string? reason)
    {
        value = null;
        reason = null;

        if (storedValue is null || storedValue == "null")
        {
            if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null)
            {
                reason = L["AbpAdmin:EntityRestoreNullToNonNullable", targetType.Name].Value;
            }
            return reason is null;
        }

        if (storedValue == SensitiveEntityProperties.RedactedMarker)
        {
            reason = L["AbpAdmin:EntityRestoreSkippedRedacted"].Value;
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize(storedValue, targetType);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
        }

        var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;
        try
        {
            if (underlyingType.IsEnum)
            {
                value = Enum.Parse(underlyingType, storedValue, ignoreCase: true);
                return true;
            }

            if (underlyingType == typeof(Guid))
            {
                value = Guid.Parse(storedValue);
                return true;
            }

            if (underlyingType == typeof(string))
            {
                value = storedValue;
                return true;
            }

            value = Convert.ChangeType(storedValue, underlyingType, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            reason = L["AbpAdmin:EntityRestoreConvertFailed", targetType.Name].Value;
            return false;
        }
    }

    private async Task<IQueryable<AuditLog>> GetStatisticsQueryAsync(GetAuditLogStatisticsInput input)
    {
        var startTime = input.StartTime ?? Clock.Now.AddDays(-7);
        var endTime = input.EndTime ?? Clock.Now;

        var repository = LazyServiceProvider.LazyGetRequiredService<IRepository<AuditLog, Guid>>();
        var queryable = await repository.GetQueryableAsync();
        return queryable.Where(x => x.ExecutionTime >= startTime && x.ExecutionTime <= endTime);
    }

    /// <summary>统计审计日志的平均执行时长。</summary>
    public virtual async Task<List<AuditLogAverageDurationDto>> GetAverageExecutionDurationPerDayAsync(
        GetAuditLogStatisticsInput input)
    {
        var queryable = await GetStatisticsQueryAsync(input);
        return await AsyncExecuter.ToListAsync(queryable
            .GroupBy(x => x.ExecutionTime.Date)
            .Select(g => new AuditLogAverageDurationDto
            {
                Date = g.Key,
                AvgExecutionDuration = g.Average(x => x.ExecutionDuration)
            })
            .OrderBy(x => x.Date));
    }

    /// <summary>统计错误率。HTTP 状态码不低于 400 或存在异常时计为错误。</summary>
    public virtual async Task<AuditLogErrorRateDto> GetErrorRateAsync(
        GetAuditLogStatisticsInput input)
    {
        var baseQuery = await GetStatisticsQueryAsync(input);

        var totalPerDay = await AsyncExecuter.ToListAsync(
            baseQuery
                .GroupBy(x => x.ExecutionTime.Date)
                .Select(g => new { Date = g.Key, Count = g.Count() })
                .OrderBy(x => x.Date));

        var errorPerDay = await AsyncExecuter.ToListAsync(
            baseQuery
                .Where(AuditLogQueryExtensions.IsErrorPredicate())
                .GroupBy(x => x.ExecutionTime.Date)
                .Select(g => new { Date = g.Key, Count = g.Count() })
                .OrderBy(x => x.Date));

        var errorCount = errorPerDay.Sum(x => (long)x.Count);
        var totalCount = totalPerDay.Sum(x => (long)x.Count);

        var dataPoints = totalPerDay
            .GroupBy(x => x.Date)
            .Select(g =>
            {
                var dayTotal = (long)g.Sum(x => x.Count);
                var dayError = (long)errorPerDay
                    .Where(x => x.Date == g.Key)
                    .Sum(x => x.Count);
                return new AuditLogErrorRateDataPoint
                {
                    Date = g.Key,
                    TotalCount = dayTotal,
                    ErrorCount = dayError,
                    ErrorRate = dayTotal == 0 ? 0 : Math.Round((double)dayError / dayTotal * 100, 2)
                };
            })
            .ToList();

        return new AuditLogErrorRateDto
        {
            TotalCount = totalCount,
            ErrorCount = errorCount,
            ErrorRate = totalCount == 0 ? 0 : Math.Round((double)errorCount / totalCount * 100, 2),
            DataPoints = dataPoints
        };
    }

    private static List<EntityPropertyChangeDto> MapPropertyChanges(EntityChange change) =>
        change.PropertyChanges.Select(p => new EntityPropertyChangeDto
        {
            PropertyName = p.PropertyName,
            OriginalValue = p.OriginalValue,
            NewValue = p.NewValue
        }).ToList();

    private static AuditLogDto Map(AuditLog log, bool includeDetails = false)
    {
        var dto = new AuditLogDto
        {
            Id = log.Id,
            ApplicationName = log.ApplicationName,
            UserName = log.UserName,
            ExecutionTime = log.ExecutionTime,
            ExecutionDuration = log.ExecutionDuration,
            ClientIpAddress = log.ClientIpAddress,
            ClientId = log.ClientId,
            HttpMethod = log.HttpMethod,
            Url = log.Url,
            Exceptions = log.Exceptions,
            HttpStatusCode = log.HttpStatusCode.HasValue ? (int)log.HttpStatusCode.Value : null,
            CorrelationId = log.CorrelationId
        };
        if (includeDetails)
        {
            dto.Actions = log.Actions.Select(x => new AuditLogActionDto
            {
                Id = x.Id,
                ServiceName = x.ServiceName,
                MethodName = x.MethodName,
                ExecutionDuration = x.ExecutionDuration
            }).ToList();
            dto.EntityChanges = log.EntityChanges.Select(x => new EntityChangeDto
            {
                Id = x.Id,
                EntityTypeFullName = x.EntityTypeFullName,
                EntityId = x.EntityId,
                ChangeType = (byte)x.ChangeType,
                PropertyChanges = MapPropertyChanges(x)
            }).ToList();
        }

        return dto;
    }
}
