using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.HttpStubs;
using AbpAdmin.ScheduledJobs;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.Monitoring;

public abstract class HttpProbeJobHandlerTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly RecordingHttpProbeHandler _handler;
    private readonly HttpProbeJobHandler _jobHandler;
    private readonly ILocalEventBus _localEventBus;

    private HttpProbeFailedEto? _received;

    protected HttpProbeJobHandlerTests()
    {
        _handler = GetRequiredService<RecordingHttpProbeHandler>();
        _jobHandler = GetRequiredService<IEnumerable<IScheduledJobHandler>>()
            .OfType<HttpProbeJobHandler>().ShouldHaveSingleItem();
        _localEventBus = GetRequiredService<ILocalEventBus>();
        _handler.Reset();
    }

    private static ScheduledJobContext Context(string? payload) => new()
    {
        JobType = ScheduledJobConsts.HttpProbeJobType,
        Payload = payload,
        CancellationToken = CancellationToken.None,
    };

    private void SubscribeOnce()
    {
        _received = null;
        _localEventBus.Subscribe<HttpProbeFailedEto>(eto =>
        {
            _received = eto;
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Success_2xx_passes_without_failure_event()
    {
        _handler.Enqueue(HttpStatusCode.OK, "");
        SubscribeOnce();

        await _jobHandler.ExecuteAsync(Context("""{"Url":"http://probe.test/health"}"""));

        var request = _handler.RecordedRequests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.RequestUri.ToString().ShouldBe("http://probe.test/health");
        _received.ShouldBeNull();
    }

    [Fact]
    public async Task ExpectedStatusCode_exact_match_passes()
    {
        _handler.Enqueue(HttpStatusCode.Created, "");
        SubscribeOnce();

        await _jobHandler.ExecuteAsync(Context(
            """{"Url":"http://probe.test/created","ExpectedStatusCode":201}"""));

        _received.ShouldBeNull();
    }

    [Fact]
    public async Task Non_2xx_fails_publishes_event_then_throws()
    {
        _handler.Enqueue(HttpStatusCode.ServiceUnavailable, "boom");
        SubscribeOnce();

        var exception = await Should.ThrowAsync<AbpException>(() =>
            _jobHandler.ExecuteAsync(Context("""{"Url":"http://probe.test/health"}""")));

        exception.Message.ShouldContain("探活失败");
        exception.Message.ShouldContain("503");
        _received.ShouldNotBeNull();
        _received.Url.ShouldBe("http://probe.test/health");
        _received.StatusCode.ShouldBe(503);
        _received.ErrorMessage.ShouldNotBeNull();
        _received.ErrorMessage.ShouldContain("unexpected status code");
    }

    [Fact]
    public async Task ExpectedStatusCode_mismatch_fails_even_when_2xx()
    {
        _handler.Enqueue(HttpStatusCode.OK, "");
        SubscribeOnce();

        var exception = await Should.ThrowAsync<AbpException>(() =>
            _jobHandler.ExecuteAsync(Context(
                """{"Url":"http://probe.test/health","ExpectedStatusCode":204}""")));

        exception.Message.ShouldContain("探活失败");
        _received.ShouldNotBeNull();
        _received.StatusCode.ShouldBe(200);
    }

    [Fact]
    public async Task Network_error_fails_with_null_status_and_publishes_event()
    {
        _handler.EnqueueException(() => new HttpRequestException("connection refused"));
        SubscribeOnce();

        var exception = await Should.ThrowAsync<AbpException>(() =>
            _jobHandler.ExecuteAsync(Context("""{"Url":"http://probe.test/health"}""")));

        exception.Message.ShouldContain("无响应");
        _received.ShouldNotBeNull();
        _received.StatusCode.ShouldBeNull();
        _received.ErrorMessage.ShouldNotBeNull();
        _received.ErrorMessage.ShouldContain("connection refused");
    }

    [Fact]
    public async Task Missing_payload_fails_fast_without_request()
    {
        SubscribeOnce();

        var exception = await Should.ThrowAsync<AbpException>(() =>
            _jobHandler.ExecuteAsync(Context(null)));

        exception.Message.ShouldContain("示例");
        _handler.RecordedRequests.ShouldBeEmpty();
        _received.ShouldBeNull();
    }

    [Fact]
    public async Task Invalid_json_payload_fails_fast_without_request()
    {
        SubscribeOnce();

        var exception = await Should.ThrowAsync<AbpException>(() =>
            _jobHandler.ExecuteAsync(Context("not-json")));

        exception.Message.ShouldContain("合法 JSON");
        _handler.RecordedRequests.ShouldBeEmpty();
        _received.ShouldBeNull();
    }

    [Fact]
    public async Task Non_http_url_fails_fast_without_request()
    {
        SubscribeOnce();

        var exception = await Should.ThrowAsync<AbpException>(() =>
            _jobHandler.ExecuteAsync(Context("""{"Url":"ftp://probe.test/file"}""")));

        exception.Message.ShouldContain("http(s)");
        _handler.RecordedRequests.ShouldBeEmpty();
        _received.ShouldBeNull();
    }

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data/", "169.254.169.254")]
    [InlineData("http://127.0.0.1:9000/health", "127.0.0.1")]
    [InlineData("http://10.0.0.5/health", "10.0.0.5")]
    [InlineData("http://[::1]/health", "::1")]
    public async Task Intranet_target_blocked_without_request(string url, string blockedHost)
    {
        SubscribeOnce();

        var exception = await Should.ThrowAsync<AbpException>(() =>
            _jobHandler.ExecuteAsync(Context($"{{\"Url\":\"{url}\"}}")));

        exception.Message.ShouldContain("SSRF 防线");
        exception.Message.ShouldContain(blockedHost);
        _handler.RecordedRequests.ShouldBeEmpty();
        _received.ShouldNotBeNull();
        _received.Url.ShouldBe(url);
        _received.StatusCode.ShouldBeNull();
        _received.ErrorMessage.ShouldNotBeNull();
        _received.ErrorMessage.ShouldContain(blockedHost);
    }
}
