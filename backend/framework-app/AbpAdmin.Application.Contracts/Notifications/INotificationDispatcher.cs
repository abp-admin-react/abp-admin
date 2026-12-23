using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using EasyAbp.NotificationService.Notifications;

namespace AbpAdmin.Notifications;

public interface INotificationDispatcher
{
    Task SendEmailAsync(SendEmailNotificationInput input);

    Task SendSmsAsync(SendSmsNotificationInput input);

    Task SendInAppAsync(SendInAppNotificationInput input);

    Task<Guid> BroadcastAsync(BroadcastNotificationInput input);

    Task SendEmailBatchAsync(Guid? tenantId, List<NotificationUserInfoModel> users, string subject, string body);

    Task SendSmsBatchAsync(Guid? tenantId, List<NotificationUserInfoModel> users, string text, IDictionary<string, object> properties);

    Task SendInAppBatchAsync(Guid? tenantId, List<NotificationUserInfoModel> users, string title, string body);
}

public class SendEmailNotificationInput
{
    [Required]
    public List<Guid> UserIds { get; set; } = new();

    [Required]
    public string Subject { get; set; } = default!;

    [Required]
    public string Body { get; set; } = default!;
}

public class SendSmsNotificationInput
{
    [Required]
    public List<Guid> UserIds { get; set; } = new();

    /// <summary>
    /// 短信内容。阿里云路径：模板参数 JSON（如 {"code":"123456"}）；腾讯云路径：不读 Text，
    /// 参数走 Properties["TemplateParamSet"]。
    /// </summary>
    [Required]
    public string Text { get; set; } = default!;

    /// <summary>渠道属性：阿里云 SignName/TemplateCode，腾讯云 TemplateID/TemplateParamSet。</summary>
    public Dictionary<string, object>? Properties { get; set; }
}

public class SendInAppNotificationInput
{
    [Required]
    public List<Guid> UserIds { get; set; } = new();

    [Required]
    public string Title { get; set; } = default!;

    [Required]
    public string Body { get; set; } = default!;
}

public class BroadcastNotificationInput
{
    /// <summary>All / Role / OrganizationUnit。</summary>
    [Required]
    public string TargetType { get; set; } = default!;

    /// <summary>角色 Id 或组织单元 Id；TargetType = All 时为 null。</summary>
    public Guid? TargetId { get; set; }

    /// <summary>渠道集合：Mailing / Sms / InApp，至少一个。</summary>
    [Required]
    public List<string> NotificationMethods { get; set; } = new();

    /// <summary>标题（邮件 Subject / 站内信标题）。</summary>
    [Required]
    public string Title { get; set; } = default!;

    /// <summary>正文（邮件 / 站内信）。</summary>
    [Required]
    public string Body { get; set; } = default!;

    /// <summary>含 Sms 渠道时的短信内容/模板参数 JSON；不填则回落用 Body。</summary>
    public string? SmsText { get; set; }

    /// <summary>含 Sms 渠道时的渠道属性（模板编码/签名/参数）。</summary>
    public Dictionary<string, object>? SmsProperties { get; set; }
}
