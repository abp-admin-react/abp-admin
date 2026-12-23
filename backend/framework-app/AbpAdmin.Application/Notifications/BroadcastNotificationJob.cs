using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EasyAbp.NotificationService.Notifications;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Json;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Notifications;

public class BroadcastNotificationJob : IAsyncBackgroundJob<BroadcastNotificationJobArgs>, ITransientDependency
{
    public const int BatchSize = 500;

    private readonly IRepository<NotificationBroadcast, Guid> _broadcastRepository;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IBackgroundJobManager _backgroundJobManager;
    private readonly INotificationDispatcher _notificationDispatcher;
    private readonly IJsonSerializer _jsonSerializer;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IClock _clock;
    private readonly ILogger<BroadcastNotificationJob> _logger;

    public BroadcastNotificationJob(
        IRepository<NotificationBroadcast, Guid> broadcastRepository,
        IRepository<IdentityUser, Guid> userRepository,
        ICurrentTenant currentTenant,
        IUnitOfWorkManager unitOfWorkManager,
        IBackgroundJobManager backgroundJobManager,
        INotificationDispatcher notificationDispatcher,
        IJsonSerializer jsonSerializer,
        IAsyncQueryableExecuter asyncExecuter,
        IClock clock,
        ILogger<BroadcastNotificationJob> logger)
    {
        _broadcastRepository = broadcastRepository;
        _userRepository = userRepository;
        _currentTenant = currentTenant;
        _unitOfWorkManager = unitOfWorkManager;
        _backgroundJobManager = backgroundJobManager;
        _notificationDispatcher = notificationDispatcher;
        _jsonSerializer = jsonSerializer;
        _asyncExecuter = asyncExecuter;
        _clock = clock;
        _logger = logger;
    }

    public virtual async Task ExecuteAsync(BroadcastNotificationJobArgs args)
    {
        using (_currentTenant.Change(args.TenantId))
        {
            using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
            {
                var broadcast = await _broadcastRepository.GetAsync(args.BroadcastId);

                if (broadcast.State is NotificationBroadcastStates.Completed or NotificationBroadcastStates.Failed
                    or NotificationBroadcastStates.Cancelled)
                {
                    return;
                }

                if (broadcast.State == NotificationBroadcastStates.Pending)
                {
                    broadcast.Start();
                }

                try
                {
                    var methods = broadcast.NotificationMethods.Split(',', StringSplitOptions.TrimEntries);
                    NotificationDispatcher.ValidateMethods(methods);
                    var pageUsers = await GetTargetUserPageAsync(broadcast);

                    if (pageUsers.Count == 0)
                    {
                        broadcast.Complete(_clock);
                        await _broadcastRepository.UpdateAsync(broadcast);
                        await uow.CompleteAsync();
                        _logger.LogInformation("广播 {BroadcastId} 完成，共 {SentCount}/{TotalCount} 条创建。",
                            broadcast.Id, broadcast.SentCount, broadcast.TotalCount);
                        return;
                    }

                    foreach (var method in methods)
                    {
                        await PublishBatchAsync(method, broadcast, pageUsers);
                    }

                    broadcast.Advance(pageUsers[^1].Id, pageUsers.Count);
                }
                catch (BusinessException ex) when (ex.Code is AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastMethods
                                                  or AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastTarget)
                {
                    broadcast.Fail(_clock);
                    await _broadcastRepository.UpdateAsync(broadcast);
                    await uow.CompleteAsync();
                    _logger.LogError(ex, "广播 {BroadcastId} 因确定性错误 {ErrorCode} 终止，已创建 {SentCount}/{TotalCount} 条。",
                        broadcast.Id, ex.Code, broadcast.SentCount, broadcast.TotalCount);
                    return;
                }

                try
                {
                    await _broadcastRepository.UpdateAsync(broadcast);
                    await uow.CompleteAsync();
                }
                catch (AbpDbConcurrencyException ex)
                {
                    _logger.LogWarning(ex,
                        "广播 {BroadcastId} 游标写回遇乐观并发冲突（疑似多链并发），本链终止退出，由并发链继续推进。",
                        args.BroadcastId);
                    return;
                }
            }

            using (var enqueueUow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
            {
                await _backgroundJobManager.EnqueueAsync(
                    new BroadcastNotificationJobArgs(args.TenantId, args.BroadcastId));
                await enqueueUow.CompleteAsync();
            }
        }
    }

    protected virtual async Task<List<IdentityUser>> GetTargetUserPageAsync(NotificationBroadcast broadcast)
    {
        var queryable = await _userRepository.GetQueryableAsync();

        queryable = queryable.ApplyBroadcastTarget(broadcast.TargetType, broadcast.TargetId);

        var cursor = broadcast.LastProcessedUserId;
        if (cursor.HasValue)
        {
            queryable = queryable.Where(u => u.Id > cursor.Value);
        }

        return await _asyncExecuter.ToListAsync(queryable.OrderBy(u => u.Id).Take(BatchSize));
    }

    protected virtual async Task PublishBatchAsync(string method, NotificationBroadcast broadcast, List<IdentityUser> users)
    {
        var userModels = users.Select(u => new NotificationUserInfoModel(u.Id, u.UserName)).ToList();

        switch (method)
        {
            case NotificationMethodConsts.Mailing:
                await _notificationDispatcher.SendEmailBatchAsync(broadcast.TenantId, userModels, broadcast.Title, broadcast.Body);
                break;
            case NotificationMethodConsts.Sms:
                await _notificationDispatcher.SendSmsBatchAsync(
                    broadcast.TenantId,
                    userModels,
                    broadcast.SmsText ?? broadcast.Body,
                    DeserializeSmsProperties(broadcast));
                break;
            case NotificationMethodConsts.InApp:
                await _notificationDispatcher.SendInAppBatchAsync(broadcast.TenantId, userModels, broadcast.Title, broadcast.Body);
                break;
            default:
                throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastMethods)
                    .WithData("Method", method);
        }
    }

    protected virtual Dictionary<string, object> DeserializeSmsProperties(NotificationBroadcast broadcast)
    {
        return broadcast.SmsPropertiesJson.IsNullOrWhiteSpace()
            ? new Dictionary<string, object>()
            : _jsonSerializer.Deserialize<Dictionary<string, object>>(broadcast.SmsPropertiesJson);
    }
}

[Serializable]
public class BroadcastNotificationJobArgs : IMultiTenant
{
    public Guid? TenantId { get; set; }

    public Guid BroadcastId { get; set; }

    public BroadcastNotificationJobArgs()
    {
    }

    public BroadcastNotificationJobArgs(Guid? tenantId, Guid broadcastId)
    {
        TenantId = tenantId;
        BroadcastId = broadcastId;
    }
}
