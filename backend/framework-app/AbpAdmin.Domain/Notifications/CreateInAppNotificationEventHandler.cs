using System.Threading.Tasks;
using EasyAbp.NotificationService.NotificationInfos;
using EasyAbp.NotificationService.Notifications;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Uow;

namespace AbpAdmin.Notifications;

public class CreateInAppNotificationEventHandler : IDistributedEventHandler<CreateInAppNotificationEto>, ITransientDependency
{
    private readonly INotificationRepository _notificationRepository;
    private readonly INotificationInfoRepository _notificationInfoRepository;
    private readonly InAppNotificationManager _inAppNotificationManager;

    public CreateInAppNotificationEventHandler(
        INotificationRepository notificationRepository,
        INotificationInfoRepository notificationInfoRepository,
        InAppNotificationManager inAppNotificationManager)
    {
        _notificationRepository = notificationRepository;
        _notificationInfoRepository = notificationInfoRepository;
        _inAppNotificationManager = inAppNotificationManager;
    }

    [UnitOfWork(true)]
    public virtual async Task HandleEventAsync(CreateInAppNotificationEto eventData)
    {
        var (notifications, notificationInfo) = await _inAppNotificationManager.CreateAsync(eventData);

        await _notificationInfoRepository.InsertAsync(notificationInfo, true);

        await _notificationRepository.InsertManyAsync(notifications, autoSave: true);
    }
}
