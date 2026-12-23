using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Webhooks;

public class WebhookSubscriptionEvent : Entity
{
    public virtual Guid SubscriptionId { get; protected set; }

    public virtual string EventName { get; protected set; } = default!;

    protected WebhookSubscriptionEvent() { }

    public WebhookSubscriptionEvent(Guid subscriptionId, string eventName)
    {
        SubscriptionId = subscriptionId;
        EventName = Check.NotNullOrWhiteSpace(eventName, nameof(eventName), WebhooksConsts.MaxEventNameLength);
    }

    public override object[] GetKeys() => new object[] { SubscriptionId, EventName };
}
