using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Notifications;

/// <summary>管理全部通知和发送记录，要求通知管理权限。</summary>
public interface INotificationManagementAppService : IApplicationService
{
    Task<PagedResultDto<NotificationListItemDto>> QueryAsync(bool includeRetries, GridQueryInput input);

    Task<PagedResultDto<NotificationListItemDto>> GetListAsync(GetNotificationListInput input);

    /// <summary>详情 + 完整尝试链（原记录 + 所有重试记录，按时间升序）。</summary>
    Task<NotificationDetailDto> GetAsync(Guid id);

    /// <summary>仅当整条发送链都失败时才允许重试，重试记录统一指向原通知。</summary>
    Task RetryAsync(Guid id);

    /// <summary>发公告（fan-out 后台作业分批），返回批次 id。</summary>
    Task<Guid> BroadcastAsync(BroadcastNotificationInput input);

    /// <summary>仅估算当前租户的目标账号数，不写入通知或创建广播批次。</summary>
    Task<NotificationAudienceDto> PreviewAudienceAsync(NotificationAudienceInput input);

    /// <summary>手动发送给指定用户（逐渠道调 INotificationDispatcher）。</summary>
    Task SendToUsersAsync(SendToUsersNotificationInput input);

    /// <summary>查广播批次进度。</summary>
    Task<NotificationBroadcastDto> GetBroadcastAsync(Guid id);
}

public class SendToUsersNotificationInput
{
    [Required]
    public List<Guid> UserIds { get; set; } = new();

    /// <summary>渠道集合：Mailing / Sms / InApp，至少一个。</summary>
    [Required]
    public List<string> NotificationMethods { get; set; } = new();

    [Required]
    public string Title { get; set; } = default!;

    [Required]
    public string Body { get; set; } = default!;

    public string? SmsText { get; set; }

    public Dictionary<string, object>? SmsProperties { get; set; }

    /// <summary>目标租户。宿主向租户用户投递时必须指定，省略时沿用当前租户。租户用户不能跨租户投递。</summary>
    public Guid? TenantId { get; set; }
}

public class GetNotificationListInput : PagedAndSortedResultRequestDto
{
    public string? NotificationMethod { get; set; }

    public bool? Success { get; set; }

    /// <summary>只看待发送（Success == null）。与 Success 二选一（Success 优先）。</summary>
    public bool PendingOnly { get; set; }

    public string? UserName { get; set; }

    public DateTime? CreationTimeStart { get; set; }

    public DateTime? CreationTimeEnd { get; set; }

    /// <summary>是否同时列出重试记录，默认只列原始通知。</summary>
    public bool IncludeRetries { get; set; }
}

[Serializable]
public class NotificationListItemDto
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string? UserName { get; set; }

    public Guid NotificationInfoId { get; set; }

    public string? NotificationMethod { get; set; }

    /// <summary>null = 待发送。</summary>
    public bool? Success { get; set; }

    public DateTime? CompletionTime { get; set; }

    public string? FailureReason { get; set; }

    public DateTime CreationTime { get; set; }

    /// <summary>重试行所属的原通知 ID。列表只在原通知行提供重试入口。</summary>
    public Guid? RetryForNotificationId { get; set; }

    /// <summary>该原始通知的重试次数。</summary>
    public int RetryCount { get; set; }

    /// <summary>最终状态：有重试时取最后一次尝试的 Success，否则取本行的 Success。</summary>
    public bool? FinalSuccess { get; set; }
}

[Serializable]
public class NotificationDetailDto : NotificationListItemDto
{
    /// <summary>NotificationInfo 的 ExtraProperties（标题/正文等都在里面——模块没有结构化正文列）。</summary>
    public Dictionary<string, object?>? NotificationInfoProperties { get; set; }

    /// <summary>完整尝试链（含本记录；原记录在前，重试按时间升序）。</summary>
    public List<NotificationAttemptDto> Attempts { get; set; } = new();
}

[Serializable]
public class NotificationAttemptDto
{
    public Guid Id { get; set; }

    public bool? Success { get; set; }

    public DateTime? CompletionTime { get; set; }

    public string? FailureReason { get; set; }

    public DateTime CreationTime { get; set; }
}

[Serializable]
public class NotificationBroadcastDto
{
    public Guid Id { get; set; }

    public string? TargetType { get; set; }

    public Guid? TargetId { get; set; }

    public string? NotificationMethods { get; set; }

    public string? Title { get; set; }

    public string? Body { get; set; }

    public int TotalCount { get; set; }

    public int SentCount { get; set; }

    public int FailedCount { get; set; }

    public string? State { get; set; }

    public DateTime CreationTime { get; set; }

    public DateTime? CompletionTime { get; set; }
}

public class NotificationAudienceInput
{
    [Required]
    public string TargetType { get; set; } = string.Empty;

    public Guid? TargetId { get; set; }

    public List<Guid>? UserIds { get; set; }
}

public class NotificationAudienceDto
{
    public Guid? TenantId { get; set; }

    public string? TenantName { get; set; }

    public int Count { get; set; }
}
