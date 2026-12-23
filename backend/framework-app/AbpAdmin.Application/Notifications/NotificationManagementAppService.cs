using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using EasyAbp.NotificationService.NotificationInfos;
using EasyAbp.NotificationService.Notifications;
using EasyAbp.NotificationService.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using AbpAdmin.OperationLogs;
using Volo.Abp.Uow;
using Volo.Abp.Identity;

namespace AbpAdmin.Notifications;

/// <summary>管理全部通知及发送记录，要求通知管理权限。</summary>
[Authorize(NotificationServicePermissions.Notification.Manage)]
public class NotificationManagementAppService : ApplicationService, INotificationManagementAppService
{
    protected const string DefaultSorting = nameof(NotificationListItemDto.CreationTime) + " DESC";

    protected static readonly string[] AllowedSortingColumns =
    {
        nameof(NotificationListItemDto.CreationTime),
        nameof(NotificationListItemDto.UserName),
        nameof(NotificationListItemDto.NotificationMethod),
        nameof(NotificationListItemDto.Success)
    };
    private readonly INotificationRepository _notificationRepository;
    private readonly INotificationInfoRepository _notificationInfoRepository;
    private readonly IRepository<NotificationBroadcast, Guid> _broadcastRepository;
    private readonly INotificationDispatcher _notificationDispatcher;
    private readonly INotificationRetryLock _retryLock;
    private readonly IRepository<IdentityUser, Guid> _users;

    public NotificationManagementAppService(
        INotificationRepository notificationRepository,
        INotificationInfoRepository notificationInfoRepository,
        IRepository<NotificationBroadcast, Guid> broadcastRepository,
        INotificationDispatcher notificationDispatcher,
        INotificationRetryLock retryLock,
        IRepository<IdentityUser, Guid> users)
    {
        _notificationRepository = notificationRepository;
        _notificationInfoRepository = notificationInfoRepository;
        _broadcastRepository = broadcastRepository;
        _notificationDispatcher = notificationDispatcher;
        _retryLock = retryLock;
        _users = users;
    }

    public virtual async Task<PagedResultDto<NotificationListItemDto>> QueryAsync(bool includeRetries, GridQueryInput input)
    {
        var all = await _notificationRepository.GetQueryableAsync();
        var rows = from n in all
                   where includeRetries || n.RetryForNotificationId == null
                   select new NotificationListItemDto
                   {
                       Id = n.Id, RetryForNotificationId = n.RetryForNotificationId, UserId = n.UserId, UserName = n.UserName, NotificationInfoId = n.NotificationInfoId,
                       NotificationMethod = n.NotificationMethod, Success = n.Success, CompletionTime = n.CompletionTime,
                       FailureReason = n.FailureReason, CreationTime = n.CreationTime, RetryCount = all.Count(r => r.RetryForNotificationId == n.Id),
                       FinalSuccess = all.Any(r => r.RetryForNotificationId == n.Id) ? all.Where(r => r.RetryForNotificationId == n.Id).OrderByDescending(r => r.CreationTime).ThenByDescending(r => r.Id)
                           .Select(r => r.Success).FirstOrDefault() : n.Success
                   };
        var grid = new GridQueryDefinition<NotificationListItemDto>()
            .Field("creationTime", x => x.CreationTime)
            .SearchableField("notificationMethod", x => x.NotificationMethod)
            .SearchableField("userName", x => x.UserName ?? x.UserId.ToString())
            .SearchableField("failureReason", x => x.FailureReason)
            .Field("retryCount", x => x.RetryCount)
            .Field("finalSuccess", x => x.FinalSuccess == true ? "true" : x.FinalSuccess == false ? "false" : "pending");
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "creationTime", true, x => x.Id,
            x => x);
        return new PagedResultDto<NotificationListItemDto>(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<NotificationListItemDto>> GetListAsync(GetNotificationListInput input)
    {
        var queryable = await _notificationRepository.GetQueryableAsync();

        queryable = queryable
            .WhereIf(!input.NotificationMethod.IsNullOrWhiteSpace(), n => n.NotificationMethod == input.NotificationMethod)
            .WhereIf(input.Success.HasValue, n => n.Success == input.Success)
            .WhereIf(!input.Success.HasValue && input.PendingOnly, n => n.Success == null)
            .WhereIf(!input.UserName.IsNullOrWhiteSpace(), n => n.UserName.Contains(input.UserName!))
            .WhereIf(input.CreationTimeStart.HasValue, n => n.CreationTime >= input.CreationTimeStart)
            .WhereIf(input.CreationTimeEnd.HasValue, n => n.CreationTime <= input.CreationTimeEnd)
            .WhereIf(!input.IncludeRetries, n => n.RetryForNotificationId == null);

        var totalCount = await AsyncExecuter.CountAsync(queryable);

        var sorting = input.Sorting.IsNullOrWhiteSpace() ? DefaultSorting : NormalizeSorting(input.Sorting!);
        var items = await AsyncExecuter.ToListAsync(
            queryable.OrderBy(sorting).Skip(input.SkipCount).Take(input.MaxResultCount));

        var pageIds = items.Select(x => x.Id).ToList();

        var retries = pageIds.Count == 0
            ? new List<Notification>()
            : await AsyncExecuter.ToListAsync(
                (await _notificationRepository.GetQueryableAsync())
                    .Where(n => n.RetryForNotificationId != null && pageIds.Contains(n.RetryForNotificationId.Value)));

        var retryGroups = retries.GroupBy(n => n.RetryForNotificationId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        return new PagedResultDto<NotificationListItemDto>(
            totalCount,
            items.Select(n => Map(n, retryGroups)).ToList());
    }

    public virtual async Task<NotificationDetailDto> GetAsync(Guid id)
    {
        var notification = await _notificationRepository.GetAsync(id);
        var info = await _notificationInfoRepository.GetAsync(notification.NotificationInfoId);

        var rootId = notification.RetryForNotificationId ?? notification.Id;
        var chain = await AsyncExecuter.ToListAsync(
            (await _notificationRepository.GetQueryableAsync())
                .Where(n => n.Id == rootId || n.RetryForNotificationId == rootId)
                .OrderBy(n => n.RetryForNotificationId != null).ThenBy(n => n.CreationTime).ThenBy(n => n.Id));

        var retryGroups = chain.Where(n => n.RetryForNotificationId != null)
            .GroupBy(n => n.RetryForNotificationId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var detail = new NotificationDetailDto
        {
            NotificationInfoProperties = info.ExtraProperties.ToDictionary(x => x.Key, x => x.Value),
            Attempts = chain.Select(n => new NotificationAttemptDto
            {
                Id = n.Id,
                Success = n.Success,
                CompletionTime = n.CompletionTime,
                FailureReason = n.FailureReason,
                CreationTime = n.CreationTime
            }).ToList()
        };
        CopyTo(notification, detail, retryGroups);
        return detail;
    }

    /// <summary>仅当原通知及全部重试都明确失败时允许重试，可传入原通知或重试记录 ID。</summary>
    public virtual async Task RetryAsync(Guid id)
    {
        using var transaction = UnitOfWorkManager.Current?.Options.IsTransactional == true
            ? null
            : UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var requested = await _notificationRepository.GetAsync(id);
        var rootId = requested.RetryForNotificationId ?? requested.Id;
        await _retryLock.AcquireAsync(rootId);

        var all = await _notificationRepository.GetQueryableAsync();
        var root = await AsyncExecuter.FirstOrDefaultAsync(all.Where(n => n.Id == rootId
            && n.RetryForNotificationId == null && n.Success == false
            && !all.Any(r => r.RetryForNotificationId == rootId && (r.Success == null || r.Success == true))));
        if (root == null)
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.OnlyFailedNotificationCanRetry);

        await _notificationRepository.InsertAsync(CreateRetryNotification(root), true);
        if (transaction != null) await transaction.CompleteAsync();
    }

    protected virtual Notification CreateRetryNotification(Notification original)
    {
        var retry = new Notification(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            original.UserId,
            original.UserName,
            original.NotificationInfoId,
            original.NotificationMethod);

        var retryProperty = typeof(Notification).GetProperty(nameof(Notification.RetryForNotificationId));
        if (retryProperty == null || !retryProperty.CanWrite)
        {
            throw new InvalidOperationException(
                "EasyAbp NotificationService 升级后 RetryForNotificationId 不可写，" +
                "请检查 NotificationManagementAppService.CreateRetryNotification 的反射契约。");
        }

        retryProperty.SetValue(retry, original.Id);
        return retry;
    }

    /// <summary>估算目标账号数，互相冲突的筛选条件不能解释为全部账号。</summary>
    public virtual async Task<NotificationAudienceDto> PreviewAudienceAsync(NotificationAudienceInput input)
    {
        var users = await _users.GetQueryableAsync();
        var audience = input.TargetType switch
        {
            "Users" when input.TargetId == null && input.UserIds is { Count: > 0 } =>
                users.Where(user => input.UserIds.Contains(user.Id)),
            _ when input.UserIds == null => users.ApplyBroadcastTarget(input.TargetType, input.TargetId),
            _ => throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastTarget)
                .WithData("TargetType", input.TargetType)
        };

        return new NotificationAudienceDto
        {
            TenantId = CurrentTenant.Id,
            TenantName = CurrentTenant.Name,
            Count = await AsyncExecuter.CountAsync(audience)
        };
    }

    public virtual Task<Guid> BroadcastAsync(BroadcastNotificationInput input)
    {
        return _notificationDispatcher.BroadcastAsync(input);
    }

    /// <summary>向指定用户发送通知。宿主可指定目标租户。</summary>
    [OperationLog("通知管理", "发送通知", Success = "向用户 {{user(input.userIds)}} 发送了通知「{{input.title}}」")]
    public virtual async Task SendToUsersAsync(SendToUsersNotificationInput input)
    {
        NotificationDispatcher.ValidateMethods(input.NotificationMethods);
        var switched = MustSwitchTenantScope(input.TenantId);
        if (!switched)
        {
            await SendToUsersCoreAsync(input);
            return;
        }

        using (CurrentTenant.Change(input.TenantId))
        {
            using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
            await SendToUsersCoreAsync(input);
            await uow.CompleteAsync();
        }
    }

    protected virtual async Task SendToUsersCoreAsync(SendToUsersNotificationInput input)
    {
        foreach (var method in input.NotificationMethods)
        {
            switch (method)
            {
                case NotificationMethodConsts.Mailing:
                    await _notificationDispatcher.SendEmailAsync(new SendEmailNotificationInput
                    {
                        UserIds = input.UserIds,
                        Subject = input.Title,
                        Body = input.Body
                    });
                    break;
                case NotificationMethodConsts.Sms:
                    await _notificationDispatcher.SendSmsAsync(new SendSmsNotificationInput
                    {
                        UserIds = input.UserIds,
                        Text = input.SmsText ?? input.Body,
                        Properties = input.SmsProperties
                    });
                    break;
                case NotificationMethodConsts.InApp:
                    await _notificationDispatcher.SendInAppAsync(new SendInAppNotificationInput
                    {
                        UserIds = input.UserIds,
                        Title = input.Title,
                        Body = input.Body
                    });
                    break;
                default:
                    throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastMethods)
                        .WithData("Methods", method);
            }
        }
    }

    protected virtual bool MustSwitchTenantScope(Guid? tenantId)
    {
        if (!tenantId.HasValue || CurrentTenant.Id == tenantId)
        {
            return false;
        }

        if (CurrentTenant.IsAvailable)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.TenantScopeSwitchDenied)
                .WithData("TenantId", tenantId.Value);
        }

        return true;
    }

    public virtual async Task<NotificationBroadcastDto> GetBroadcastAsync(Guid id)
    {
        var broadcast = await _broadcastRepository.GetAsync(id);
        return new NotificationBroadcastDto
        {
            Id = broadcast.Id,
            TargetType = broadcast.TargetType,
            TargetId = broadcast.TargetId,
            NotificationMethods = broadcast.NotificationMethods,
            Title = broadcast.Title,
            Body = broadcast.Body,
            TotalCount = broadcast.TotalCount,
            SentCount = broadcast.SentCount,
            FailedCount = broadcast.FailedCount,
            State = broadcast.State,
            CreationTime = broadcast.CreationTime,
            CompletionTime = broadcast.CompletionTime
        };
    }

    protected virtual string NormalizeSorting(string sorting)
    {
        var parts = sorting.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var column = AllowedSortingColumns.FirstOrDefault(c =>
            string.Equals(c, parts[0], StringComparison.OrdinalIgnoreCase));
        if (column == null)
        {
            return DefaultSorting;
        }

        return parts.Length == 1
            ? column
            : string.Equals(parts[1], "DESC", StringComparison.OrdinalIgnoreCase) ? column + " DESC" : column + " ASC";
    }

    private static NotificationListItemDto Map(Notification n, Dictionary<Guid, List<Notification>> retryGroups)
    {
        var dto = new NotificationListItemDto();
        CopyTo(n, dto, retryGroups);
        return dto;
    }

    private static void CopyTo(Notification n, NotificationListItemDto dto, Dictionary<Guid, List<Notification>> retryGroups)
    {
        dto.Id = n.Id;
        dto.RetryForNotificationId = n.RetryForNotificationId;
        dto.UserId = n.UserId;
        dto.UserName = n.UserName;
        dto.NotificationInfoId = n.NotificationInfoId;
        dto.NotificationMethod = n.NotificationMethod;
        dto.Success = n.Success;
        dto.CompletionTime = n.CompletionTime;
        dto.FailureReason = n.FailureReason;
        dto.CreationTime = n.CreationTime;

        if (retryGroups.TryGetValue(n.Id, out var retryList) && retryList.Count > 0)
        {
            dto.RetryCount = retryList.Count;
            dto.FinalSuccess = retryList.MaxBy(r => (r.CreationTime, r.Id))!.Success;
        }
        else
        {
            dto.RetryCount = 0;
            dto.FinalSuccess = n.Success;
        }
    }
}
