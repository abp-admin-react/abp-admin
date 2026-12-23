using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Monitoring;
using AbpAdmin.ScheduledJobs;
using AbpAdmin.Webhooks;
using AbpAdmin.Webhooks.Delivery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[DependsOn(typeof(WebhooksTestsModule))]
public class AbpAdminEntityFrameworkCoreAllowIntranetTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Singleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:SelfUrl"] = "https://test.local",
                ["App:SpaUrl"] = "http://test.localhost:8000",
                ["AuthServer:Authority"] = "https://test.local",
                ["Webhooks:AllowIntranetTargets"] = "true",
                ["HttpProbe:AllowIntranetTargets"] = "true",
            }).Build()));
    }
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreWebhookSubscriptionAllowIntranetTests : AbpAdminApplicationTestBase<AbpAdminEntityFrameworkCoreAllowIntranetTestModule>
{
    private readonly IWebhookSubscriptionAppService _subscriptionAppService;

    public EfCoreWebhookSubscriptionAllowIntranetTests()
    {
        _subscriptionAppService = GetRequiredService<IWebhookSubscriptionAppService>();
    }

    [Fact]
    public async Task Create_allows_intranet_target_when_switch_is_true()
    {
        var created = await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
        {
            WebhookUri = "http://192.168.1.10/hook",
            Secret = "s-0123456789",
            Events = new() { "e1" },
        });

        created.WebhookUri.ShouldBe("http://192.168.1.10/hook");
    }
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreHttpProbeAllowIntranetTests : AbpAdminApplicationTestBase<AbpAdminEntityFrameworkCoreAllowIntranetTestModule>
{
    [Fact]
    public async Task Probe_reaches_intranet_target_when_switch_is_true()
    {
        var handler = GetRequiredService<HttpStubs.RecordingHttpProbeHandler>();
        var jobHandler = GetRequiredService<IEnumerable<IScheduledJobHandler>>()
            .OfType<HttpProbeJobHandler>().ShouldHaveSingleItem();
        handler.Reset();
        handler.Enqueue(System.Net.HttpStatusCode.OK, "");

        await jobHandler.ExecuteAsync(new ScheduledJobContext
        {
            JobType = ScheduledJobConsts.HttpProbeJobType,
            Payload = """{"Url":"http://10.0.0.5/health"}""",
            CancellationToken = CancellationToken.None,
        });

        handler.RecordedRequests.ShouldHaveSingleItem()
            .RequestUri.ToString().ShouldBe("http://10.0.0.5/health");
    }
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreWebhookDeliveryAllowIntranetTests : AbpAdminApplicationTestBase<AbpAdminEntityFrameworkCoreAllowIntranetTestModule>
{
    [Fact]
    public async Task Delivery_reaches_intranet_target_when_switch_is_true()
    {
        var handler = GetRequiredService<HttpStubs.RecordingWebhookDeliveryHandler>();
        var deliveryJob = GetRequiredService<WebhookDeliveryJob>();
        var subscriptionRepository = GetRequiredService<IRepository<WebhookSubscription, Guid>>();
        var sendRecordRepository = GetRequiredService<IRepository<WebhookSendRecord, Guid>>();
        var guidGenerator = GetRequiredService<IGuidGenerator>();
        handler.Reset();
        handler.Enqueue(System.Net.HttpStatusCode.OK, "");

        var subscription = await subscriptionRepository.InsertAsync(
            new WebhookSubscription(
                guidGenerator.Create(),
                "http://10.0.0.5/hook",
                "s-0123456789",
                new List<string> { "e1" }),
            autoSave: true);
        var record = await sendRecordRepository.InsertAsync(
            new WebhookSendRecord(guidGenerator.Create(), subscription.Id, "e1", "{}", DateTime.UtcNow),
            autoSave: true);

        await deliveryJob.ExecuteAsync(new WebhookDeliveryJobArgs
        {
            SubscriptionId = subscription.Id,
            SendRecordId = record.Id,
            EventName = "e1",
            Payload = "{}",
        });

        handler.RecordedRequests.ShouldHaveSingleItem()
            .RequestUri.ToString().ShouldBe("http://10.0.0.5/hook");
        var reloaded = await sendRecordRepository.GetAsync(record.Id);
        reloaded.Succeeded.ShouldBeTrue();
    }
}
