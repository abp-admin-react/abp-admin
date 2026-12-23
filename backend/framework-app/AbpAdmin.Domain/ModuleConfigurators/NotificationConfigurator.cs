using EasyAbp.NotificationService.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Volo.Abp.Emailing;
using Volo.Abp.MailKit;

namespace AbpAdmin.ModuleConfigurators;

internal static class NotificationConfigurator
{
    public static void ConfigureNotificationChannels(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<NotificationServiceOptions>(options =>
        {
            options.Providers.AddProvider(new NotificationServiceProviderConfiguration(
                Notifications.InAppNotificationConsts.NotificationMethod, typeof(Notifications.InAppNotificationManager)));
        });

        services.Configure<AbpMailKitOptions>(options =>
        {
            options.SecureSocketOption = configuration.GetValue<MailKit.Security.SecureSocketOptions?>("Mailing:SecureSocketOption");
        });

        if (!configuration.GetValue<bool>("Mailing:UseRealSender", true))
        {
            services.Replace(ServiceDescriptor.Singleton<IEmailSender, Mailing.FileEmlEmailSender>());
            services.GetInitLogger<AbpAdminDomainModule>().LogWarning(
                "Mailing:UseRealSender = false：IEmailSender 已替换为 FileEmlEmailSender，邮件写入 App_Data/outgoing-emails。");
        }
    }

    public static void ConfigureSmsResolvers(this IServiceCollection services)
    {
        services.RemoveAll<Volo.Abp.Sms.ISmsSender>();
        services.AddTransient<Volo.Abp.Sms.ISmsSender, Sms.SmsSenderResolver>();
    }
}
