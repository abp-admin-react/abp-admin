using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Webhooks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

public abstract class WebhookSubscriptionAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IWebhookSubscriptionAppService _subscriptionAppService;
    private readonly IRepository<WebhookSubscriptionEvent> _eventRepository;

    protected WebhookSubscriptionAppServiceTests()
    {
        _subscriptionAppService = GetRequiredService<IWebhookSubscriptionAppService>();
        _eventRepository = GetRequiredService<IRepository<WebhookSubscriptionEvent>>();
    }

    [Fact]
    public async Task Grid_Searches_Event_Membership_Before_Paging()
    {
        var prefix = "grid." + Guid.NewGuid().ToString("N");
        foreach (var active in new[] { true, false, true })
        {
            await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
            {
                WebhookUri = "https://example.com/grid",
                IsActive = active,
                Events = [prefix + ".created", "other.event"],
                Secret = "grid-secret-0123456789"
            });
        }

        var page = await _subscriptionAppService.QueryAsync(new AbpAdmin.Grids.GridQueryInput
        {
            Keyword = prefix.ToUpperInvariant(),
            SkipCount = 1,
            MaxResultCount = 1,
            Sort = [new() { Field = "events", Direction = "asc" }],
            Filters = [new() { Field = "isActive", Conditions = [new() { Op = "eq", Value = "true" }] }]
        });
        page.TotalCount.ShouldBe(2);
        page.Items.Single().Events.ShouldContain(prefix + ".created");
    }

    [Fact]
    public async Task Grid_Tracks_One_Subscription_Even_After_Deletion()
    {
        var service = GetRequiredService<IWebhookSendRecordAppService>();
        var records = GetRequiredService<IRepository<WebhookSendRecord, Guid>>();
        var source = await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
        {
            WebhookUri = "https://example.com/source",
            Secret = "test-secret-0123456789",
            Events = ["source.changed"]
        });
        foreach (var id in new[] { source.Id, Guid.NewGuid() })
        {
            await records.InsertAsync(new WebhookSendRecord(Guid.NewGuid(), id, "source.changed", "{}", DateTime.UtcNow), true);
        }
        AbpAdmin.Grids.GridQueryInput ById(string field) => new()
        {
            MaxResultCount = 10,
            Filters = [new() { Field = field, Conditions = [new() { Op = "eq", Value = source.Id.ToString() }] }]
        };
        (await _subscriptionAppService.QueryAsync(ById("id"))).Items.Single().Id.ShouldBe(source.Id);
        await _subscriptionAppService.DeleteAsync(source.Id);
        (await _subscriptionAppService.QueryAsync(ById("id"))).TotalCount.ShouldBe(0);
        (await service.QueryAsync(ById("subscriptionId"))).Items.Single().SubscriptionId.ShouldBe(source.Id);
    }

    [Fact]
    public async Task Create_Get_Update_Delete_Full_Lifecycle()
    {
        var created = await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
        {
            WebhookUri = "https://example.com/hook",
            Secret = "test-secret-0123456789",
            Description = "E2E 订阅",
            IsActive = true,
            Events = new() { "identity.user.created", "identity.user.updated" },
        });

        created.HasSecret.ShouldBeTrue();
        created.Events.Count.ShouldBe(2);

        var got = await _subscriptionAppService.GetAsync(created.Id);
        got.WebhookUri.ShouldBe("https://example.com/hook");
        got.Events.ShouldContain("identity.user.created");

        var updated = await _subscriptionAppService.UpdateAsync(created.Id, new UpdateWebhookSubscriptionInput
        {
            WebhookUri = "https://example.com/hook-v2",
            Secret = null,
            Description = "E2E 订阅 v2",
            IsActive = false,
            Events = new() { "identity.user.deleted" },
        });

        updated.WebhookUri.ShouldBe("https://example.com/hook-v2");
        updated.IsActive.ShouldBeFalse();
        updated.Events.ShouldBe(new[] { "identity.user.deleted" });
        updated.HasSecret.ShouldBeTrue();

        await _subscriptionAppService.DeleteAsync(created.Id);
        await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(async () =>
            await _subscriptionAppService.GetAsync(created.Id));
        var orphanEvents = await _eventRepository.GetListAsync(e => e.SubscriptionId == created.Id);
        orphanEvents.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rotating_a_secret_keeps_the_description_history_without_exposing_either_secret()
    {
        const string original = "original-hook-secret";
        const string rotated = "rotated-hook-secret";
        var created = await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
        {
            WebhookUri = "https://example.com/rotate",
            Secret = original,
            Description = "before",
            Events = ["order.created"]
        });

        var auditing = GetRequiredService<IAuditingManager>();
        using var scope = auditing.BeginScope();
        var updated = await _subscriptionAppService.UpdateAsync(created.Id, new UpdateWebhookSubscriptionInput
        {
            WebhookUri = created.WebhookUri,
            Secret = rotated,
            Description = "after",
            Events = created.Events
        });

        var repository = GetRequiredService<IRepository<WebhookSubscription, Guid>>();
        (await repository.GetAsync(created.Id)).Secret.ShouldBe(rotated);
        updated.HasSecret.ShouldBeTrue();
        var changes = auditing.Current!.Log.EntityChanges.Where(change => change.EntityId == created.Id.ToString())
            .SelectMany(change => change.PropertyChanges!).ToList();
        changes.ShouldContain(p => p.PropertyName == nameof(WebhookSubscription.Description));
        changes.ShouldNotContain(p => p.PropertyName == nameof(WebhookSubscription.Secret));
        var json = System.Text.Json.JsonSerializer.Serialize(new { updated, changes });
        json.ShouldNotContain(original);
        json.ShouldNotContain(rotated);
    }

    [Fact]
    public async Task Create_Should_Reject_Duplicate_Events()
    {
        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
            {
                WebhookUri = "https://example.com/hook",
                Secret = "s-0123456789",
                Events = new() { "a.b", "a.b" },
            }));

        exception.Message.ShouldContain("a.b");
    }

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data/", "169.254.169.254")]
    [InlineData("http://127.0.0.1:9000/hook", "127.0.0.1")]
    [InlineData("http://10.0.0.5/hook", "10.0.0.5")]
    [InlineData("http://[::1]/hook", "::1")]
    public async Task Create_Should_Reject_Intranet_Targets(string uri, string blockedHost)
    {
        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
            {
                WebhookUri = uri,
                Secret = "s-0123456789",
                Events = new() { "e1" },
            }));

        exception.Message.ShouldContain(blockedHost);
    }

    [Fact]
    public async Task Create_Should_Reject_Intranet_Domain_Via_Dns()
    {
        await Should.ThrowAsync<UserFriendlyException>(() =>
            _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
            {
                WebhookUri = "http://localhost/hook",
                Secret = "s-0123456789",
                Events = new() { "e1" },
            }));
    }

    [Fact]
    public async Task Update_Should_Reject_Intranet_Target()
    {
        var created = await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
        {
            WebhookUri = "https://example.com/hook",
            Secret = "s-0123456789",
            Events = new() { "e1" },
        });

        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _subscriptionAppService.UpdateAsync(created.Id, new UpdateWebhookSubscriptionInput
            {
                WebhookUri = "http://192.168.1.10/hook",
                Description = "改指向内网",
                IsActive = true,
                Events = new() { "e1" },
            }));

        exception.Message.ShouldContain("192.168.1.10");

        var unchanged = await _subscriptionAppService.GetAsync(created.Id);
        unchanged.WebhookUri.ShouldBe("https://example.com/hook");
    }

    [Fact]
    public async Task GetList_Should_Filter_By_IsActive_And_Text()
    {
        var active = await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
        {
            WebhookUri = $"https://example.com/{Guid.NewGuid():N}",
            Secret = "s-0123456789",
            Description = "活跃订阅标记XYZ",
            IsActive = true,
            Events = new() { "e1" },
        });
        var paused = await _subscriptionAppService.CreateAsync(new CreateWebhookSubscriptionInput
        {
            WebhookUri = $"https://example.com/{Guid.NewGuid():N}",
            Secret = "s-0123456789",
            Description = "暂停订阅",
            IsActive = false,
            Events = new() { "e1" },
        });

        var byStatus = await _subscriptionAppService.GetListAsync(new GetWebhookSubscriptionListInput
        {
            IsActive = false,
            MaxResultCount = 100,
        });
        byStatus.Items.ShouldNotContain(s => s.Id == active.Id);
        byStatus.Items.ShouldContain(s => s.Id == paused.Id);

        var byText = await _subscriptionAppService.GetListAsync(new GetWebhookSubscriptionListInput
        {
            Filter = "XYZ",
            MaxResultCount = 100,
        });
        byText.TotalCount.ShouldBe(1);
        byText.Items[0].Id.ShouldBe(active.Id);
    }
}
