using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace AbpAdmin.Notifications;

public class NotificationBroadcast : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual string TargetType { get; protected set; } = default!;

    public virtual Guid? TargetId { get; protected set; }

    public virtual string NotificationMethods { get; protected set; } = default!;

    public virtual string Title { get; protected set; } = default!;

    public virtual string Body { get; protected set; } = default!;

    public virtual string? SmsText { get; protected set; }

    public virtual string? SmsPropertiesJson { get; protected set; }

    public virtual int TotalCount { get; protected set; }

    public virtual int SentCount { get; protected set; }

    public virtual int FailedCount { get; protected set; }

    public virtual Guid? LastProcessedUserId { get; protected set; }

    public virtual string State { get; protected set; } = default!;

    public virtual DateTime? CompletionTime { get; protected set; }

    protected NotificationBroadcast()
    {
    }

    public NotificationBroadcast(
        Guid id,
        Guid? tenantId,
        string targetType,
        Guid? targetId,
        string notificationMethods,
        string title,
        string body,
        string? smsText,
        string? smsPropertiesJson,
        int totalCount) : base(id)
    {
        TenantId = tenantId;
        TargetType = Check.NotNullOrWhiteSpace(targetType, nameof(targetType), NotificationBroadcastConsts.MaxTargetTypeLength);
        TargetId = targetId;
        NotificationMethods = Check.NotNullOrWhiteSpace(notificationMethods, nameof(notificationMethods), NotificationBroadcastConsts.MaxNotificationMethodsLength);
        Title = Check.NotNullOrWhiteSpace(title, nameof(title), NotificationBroadcastConsts.MaxTitleLength);
        Body = Check.NotNullOrWhiteSpace(body, nameof(body));
        SmsText = smsText;
        SmsPropertiesJson = smsPropertiesJson;
        TotalCount = totalCount;
        State = NotificationBroadcastStates.Pending;
    }

    public void Start()
    {
        State = NotificationBroadcastStates.Running;
    }

    public void Advance(Guid lastProcessedUserId, int batchSentCount)
    {
        LastProcessedUserId = lastProcessedUserId;
        SentCount += batchSentCount;
    }

    public void Complete(IClock clock)
    {
        State = NotificationBroadcastStates.Completed;
        CompletionTime = clock.Now;
    }

    public void Fail(IClock clock)
    {
        State = NotificationBroadcastStates.Failed;
        CompletionTime = clock.Now;
    }

    public void Cancel()
    {
        State = NotificationBroadcastStates.Cancelled;
    }
}

public static class NotificationBroadcastConsts
{
    public const int MaxTargetTypeLength = 32;

    public const int MaxNotificationMethodsLength = 128;

    public const int MaxTitleLength = 256;

    public const int MaxStateLength = 16;
}

public static class NotificationBroadcastTargetTypes
{
    public const string All = "All";

    public const string Role = "Role";

    public const string OrganizationUnit = "OrganizationUnit";
}

public static class NotificationBroadcastStates
{
    public const string Pending = "Pending";

    public const string Running = "Running";

    public const string Completed = "Completed";

    public const string Failed = "Failed";

    public const string Cancelled = "Cancelled";
}
