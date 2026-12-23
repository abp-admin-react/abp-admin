using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Webhooks;

public class WebhookSubscription : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual string WebhookUri { get; protected set; } = default!;

    [DisableAuditing]
    public virtual string Secret { get; protected set; } = default!;

    public virtual string? Description { get; protected set; }

    public virtual bool IsActive { get; protected set; }

    public virtual Guid? TenantId { get; protected set; }

    public virtual ICollection<WebhookSubscriptionEvent> Events { get; protected set; } = default!;

    protected WebhookSubscription() { }

    public WebhookSubscription(
        Guid id,
        string webhookUri,
        string secret,
        IEnumerable<string> events,
        string? description = null,
        bool isActive = true,
        Guid? tenantId = null)
        : base(id)
    {
        SetWebhookUri(webhookUri);
        SetSecret(secret);
        SetDescription(description);
        IsActive = isActive;
        TenantId = tenantId;
        Events = new List<WebhookSubscriptionEvent>();
        SetEvents(events);
    }

    public void SetWebhookUri(string uri)
    {
        WebhookUri = Check.NotNullOrWhiteSpace(uri, nameof(uri), WebhooksConsts.MaxWebhookUriLength);
    }

    public void SetSecret(string secret)
    {
        Secret = Check.NotNullOrWhiteSpace(secret, nameof(secret), WebhooksConsts.MaxSecretLength);
    }

    public void SetDescription(string? description)
    {
        Description = Check.Length(description, nameof(description), WebhooksConsts.MaxDescriptionLength);
    }

    public void SetIsActive(bool isActive) => IsActive = isActive;

    public void SetEvents(IEnumerable<string> eventNames)
    {
        var normalized = (eventNames ?? throw new ArgumentNullException(nameof(eventNames)))
            .Select(e => Check.NotNullOrWhiteSpace(e, nameof(eventNames), WebhooksConsts.MaxEventNameLength).Trim())
            .ToList();

        var duplicated = normalized.GroupBy(e => e).FirstOrDefault(g => g.Count() > 1);
        if (duplicated != null)
        {
            throw new ArgumentException($"Duplicated event name: {duplicated.Key}");
        }

        var current = Events.ToDictionary(e => e.EventName);
        var target = normalized.ToDictionary(e => e, e => e);

        foreach (var existing in Events.Where(e => !target.ContainsKey(e.EventName)).ToList())
        {
            Events.Remove(existing);
        }

        foreach (var eventName in normalized.Where(n => !current.ContainsKey(n)))
        {
            Events.Add(new WebhookSubscriptionEvent(Id, eventName));
        }
    }

    public bool SubscribesTo(string eventName) =>
        Events.Any(e => e.EventName == eventName);
}
