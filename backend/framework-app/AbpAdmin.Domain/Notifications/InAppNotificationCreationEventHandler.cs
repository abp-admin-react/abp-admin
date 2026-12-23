using System;
using System.Threading.Tasks;
using EasyAbp.NotificationService.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace AbpAdmin.Notifications;

public class InAppNotificationCreationEventHandler : NotificationCreationEventHandlerBase
{
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<InAppNotificationCreationEventHandler> _logger;

    protected override string NotificationMethod => InAppNotificationConsts.NotificationMethod;

    public InAppNotificationCreationEventHandler(
        IUnitOfWorkManager unitOfWorkManager,
        IServiceScopeFactory serviceScopeFactory,
        ILogger<InAppNotificationCreationEventHandler> logger)
    {
        _unitOfWorkManager = unitOfWorkManager;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    protected override Task InternalHandleEventAsync(EntityCreatedEventData<Notification> eventData)
    {
        var unitOfWork = _unitOfWorkManager.Current;
        if (unitOfWork == null)
        {
            _logger.LogWarning(
                "站内信 {NotificationId} 创建事件不在 UoW 内触发，发送作业未入队（记录已落库）。",
                eventData.Entity.Id);
            return Task.CompletedTask;
        }

        unitOfWork.OnCompleted(async () =>
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IBackgroundJobManager>()
                    .EnqueueAsync(new InAppNotificationSendingJobArgs(eventData.Entity.TenantId, eventData.Entity.Id));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception,
                    "站内信 {NotificationId} 的发送作业入队失败（记录已落库，本条实时推送丢失）。",
                    eventData.Entity.Id);
            }
        });
        return Task.CompletedTask;
    }
}

[Serializable]
public class InAppNotificationSendingJobArgs : IMultiTenant
{
    public Guid? TenantId { get; set; }

    public Guid NotificationId { get; set; }

    public InAppNotificationSendingJobArgs()
    {
    }

    public InAppNotificationSendingJobArgs(Guid? tenantId, Guid notificationId)
    {
        TenantId = tenantId;
        NotificationId = notificationId;
    }
}
