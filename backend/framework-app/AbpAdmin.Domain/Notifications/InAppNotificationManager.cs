using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.RealTime;
using EasyAbp.NotificationService.NotificationInfos;
using EasyAbp.NotificationService.Notifications;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace AbpAdmin.Notifications;

public class InAppNotificationManager : NotificationManagerBase, ITransientDependency
{
    protected override string NotificationMethod => InAppNotificationConsts.NotificationMethod;

    protected IRealTimeNotifier RealTimeNotifier => LazyServiceProvider.LazyGetRequiredService<IRealTimeNotifier>();

    [UnitOfWork(true)]
    public override async Task<(List<Notification>, NotificationInfo)> CreateAsync(CreateNotificationInfoModel model)
    {
        var notificationInfo = new NotificationInfo(GuidGenerator.Create(), CurrentTenant.Id);
        notificationInfo.SetInAppData(
            model.GetProperty<string?>(InAppNotificationConsts.TitlePropertyName),
            model.GetProperty<string?>(InAppNotificationConsts.BodyPropertyName));

        return (await CreateNotificationsAsync(notificationInfo, model), notificationInfo);
    }

    [UnitOfWork]
    protected override async Task SendNotificationAsync(Notification notification, NotificationInfo notificationInfo)
    {
        await RealTimeNotifier.NotifyUserAsync(notification.UserId, new RealTimeMessage
        {
            Name = RealTimeMessageNames.Notification
        });

        await SetNotificationResultAsync(notification, true);
    }
}
