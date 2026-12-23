using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Webhooks;

public class WebhookSendRecord : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual Guid SubscriptionId { get; protected set; }

    public virtual string EventName { get; protected set; } = default!;

    public virtual string Payload { get; protected set; } = default!;

    public virtual bool Succeeded { get; protected set; }

    public virtual int? ResponseStatusCode { get; protected set; }

    public virtual string? ResponseBody { get; protected set; }

    public virtual int AttemptCount { get; protected set; }

    public virtual DateTime LastAttemptTime { get; protected set; }

    public virtual Guid? TenantId { get; protected set; }

    protected WebhookSendRecord() { }

    public WebhookSendRecord(
        Guid id,
        Guid subscriptionId,
        string eventName,
        string payload,
        DateTime lastAttemptTime,
        Guid? tenantId = null)
        : base(id)
    {
        SubscriptionId = subscriptionId;
        EventName = eventName;
        Payload = payload;
        TenantId = tenantId;
        Succeeded = false;
        AttemptCount = 0;
        LastAttemptTime = lastAttemptTime;
    }

    public void SetResult(bool succeeded, int? statusCode, string? responseBody, int attemptCount, DateTime lastAttemptTime)
    {
        Succeeded = succeeded;
        ResponseStatusCode = statusCode;
        ResponseBody = responseBody == null
            ? null
            : responseBody.Length <= AbpAdminWebhooksConsts.MaxResponseBodyLength
                ? responseBody
                : responseBody[..AbpAdminWebhooksConsts.MaxResponseBodyLength];
        AttemptCount = attemptCount;
        LastAttemptTime = lastAttemptTime;
    }
}
