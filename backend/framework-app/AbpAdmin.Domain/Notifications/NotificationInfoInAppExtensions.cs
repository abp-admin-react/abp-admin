using EasyAbp.NotificationService.NotificationInfos;

namespace AbpAdmin.Notifications;

public static class NotificationInfoInAppExtensions
{
    public static void SetInAppData(this NotificationInfo notificationInfo, string? title, string? body)
    {
        notificationInfo.SetDataValue(InAppNotificationConsts.TitlePropertyName, title);
        notificationInfo.SetDataValue(InAppNotificationConsts.BodyPropertyName, body);
    }

    public static string? GetInAppTitle(this NotificationInfo notificationInfo)
    {
        return notificationInfo.GetDataValue(InAppNotificationConsts.TitlePropertyName) as string;
    }

    public static string? GetInAppBody(this NotificationInfo notificationInfo)
    {
        return notificationInfo.GetDataValue(InAppNotificationConsts.BodyPropertyName) as string;
    }
}
