using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Webhooks;
using AbpAdmin.Webhooks.Delivery;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreWebhookDeliveryJobTests : AbpAdminApplicationTestBase<WebhooksTestsModule>
{
    private readonly IRepository<WebhookSubscription, Guid> _subscriptionRepository;
    private readonly IRepository<WebhookSendRecord, Guid> _sendRecordRepository;
    private readonly WebhookDeliveryJob _deliveryJob;
    private readonly HttpStubs.RecordingWebhookDeliveryHandler _deliveryHandler;
    private readonly IGuidGenerator _guidGenerator;

    public EfCoreWebhookDeliveryJobTests()
    {
        _subscriptionRepository = GetRequiredService<IRepository<WebhookSubscription, Guid>>();
        _sendRecordRepository = GetRequiredService<IRepository<WebhookSendRecord, Guid>>();
        _deliveryJob = GetRequiredService<WebhookDeliveryJob>();
        _deliveryHandler = GetRequiredService<HttpStubs.RecordingWebhookDeliveryHandler>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
    }

    [Fact]
    public async Task Intranet_subscription_target_blocked_without_request()
    {
        var subscription = await _subscriptionRepository.InsertAsync(
            new WebhookSubscription(
                _guidGenerator.Create(),
                "http://169.254.169.254/latest/meta-data/",
                "s-0123456789",
                new List<string> { "e1" }),
            autoSave: true);

        var record = await _sendRecordRepository.InsertAsync(
            new WebhookSendRecord(_guidGenerator.Create(), subscription.Id, "e1", "{}", DateTime.UtcNow),
            autoSave: true);

        _deliveryHandler.Reset();
        await _deliveryJob.ExecuteAsync(new WebhookDeliveryJobArgs
        {
            SubscriptionId = subscription.Id,
            SendRecordId = record.Id,
            EventName = "e1",
            Payload = "{}",
        });

        _deliveryHandler.RecordedRequests.ShouldBeEmpty();
        var reloaded = await _sendRecordRepository.GetAsync(record.Id);
        reloaded.Succeeded.ShouldBeFalse();
        reloaded.ResponseStatusCode.ShouldBeNull();
        reloaded.ResponseBody.ShouldNotBeNull();
        reloaded.ResponseBody.ShouldContain("blocked");
        reloaded.ResponseBody.ShouldContain("169.254.169.254");
        reloaded.AttemptCount.ShouldBe(1);
    }
}
