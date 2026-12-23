using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Json;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace AbpAdmin.Webhooks.Delivery;

public class WebhookDeliveryJobArgs
{
    public Guid SubscriptionId { get; set; }

    public Guid SendRecordId { get; set; }

    public string EventName { get; set; } = default!;

    /// <summary>签名覆盖发送记录保存的 JSON 原文。重新序列化可能改变字节序列，使重发签名与原文不符。</summary>
    public string Payload { get; set; } = default!;

    public Guid? TenantId { get; set; }
}

public static class WebhookPayloadBuilder
{
    public static string Build(Guid eventId, string eventName, object? data, DateTime occurredAt, IJsonSerializer serializer)
    {
        return serializer.Serialize(new WebhookPayloadEnvelope
        {
            EventId = eventId,
            EventName = eventName,
            OccurredAt = occurredAt,
            Data = data,
        });
    }
}

/// <summary>订阅方按 eventName 和 data 解析事件。签名覆盖完整请求体，改动字段可能同时破坏解析和验签。</summary>
public class WebhookPayloadEnvelope
{
    public Guid EventId { get; set; }

    public string EventName { get; set; } = default!;

    public DateTime OccurredAt { get; set; }

    public object? Data { get; set; }
}

public class WebhookPublisher : IWebhookPublisher, ITransientDependency
{
    private readonly IRepository<WebhookSubscriptionEvent> _subscriptionEventRepository;
    private readonly IRepository<WebhookSubscription, Guid> _subscriptionRepository;
    private readonly IRepository<WebhookSendRecord, Guid> _sendRecordRepository;
    private readonly IBackgroundJobManager _backgroundJobManager;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IJsonSerializer _jsonSerializer;
    private readonly IClock _clock;
    private readonly ICurrentTenant _currentTenant;

    public WebhookPublisher(
        IRepository<WebhookSubscriptionEvent> subscriptionEventRepository,
        IRepository<WebhookSubscription, Guid> subscriptionRepository,
        IRepository<WebhookSendRecord, Guid> sendRecordRepository,
        IBackgroundJobManager backgroundJobManager,
        IGuidGenerator guidGenerator,
        IJsonSerializer jsonSerializer,
        IClock clock,
        ICurrentTenant currentTenant)
    {
        _subscriptionEventRepository = subscriptionEventRepository;
        _subscriptionRepository = subscriptionRepository;
        _sendRecordRepository = sendRecordRepository;
        _backgroundJobManager = backgroundJobManager;
        _guidGenerator = guidGenerator;
        _jsonSerializer = jsonSerializer;
        _clock = clock;
        _currentTenant = currentTenant;
    }

    public virtual async Task PublishAsync(string eventName, object? data)
    {
        var occurredAt = _clock.Now;

        var eventQueryable = await _subscriptionEventRepository.GetQueryableAsync();
        var subscriptionQueryable = await _subscriptionRepository.GetQueryableAsync();

        var subscriberIds = await (
            from e in eventQueryable
            join s in subscriptionQueryable on e.SubscriptionId equals s.Id
            where e.EventName == eventName && s.IsActive
            select s.Id).ToListAsync();

        if (subscriberIds.Count == 0)
        {
            return;
        }

        var eventId = _guidGenerator.Create();
        var payload = WebhookPayloadBuilder.Build(eventId, eventName, data, occurredAt, _jsonSerializer);

        foreach (var subscriptionId in subscriberIds)
        {
            var sendRecord = new WebhookSendRecord(
                _guidGenerator.Create(),
                subscriptionId,
                eventName,
                payload,
                occurredAt,
                tenantId: _currentTenant.Id);
            await _sendRecordRepository.InsertAsync(sendRecord);

            await _backgroundJobManager.EnqueueAsync(new WebhookDeliveryJobArgs
            {
                SubscriptionId = subscriptionId,
                SendRecordId = sendRecord.Id,
                EventName = eventName,
                Payload = payload,
                TenantId = _currentTenant.Id,
            });
        }
    }
}

public interface IWebhookPublisher
{
    Task PublishAsync(string eventName, object? data);
}
