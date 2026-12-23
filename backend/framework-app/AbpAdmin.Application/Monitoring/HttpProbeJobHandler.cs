using System;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.Http;
using AbpAdmin.ScheduledJobs;
using HttpAgent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Timing;

namespace AbpAdmin.Monitoring;

[ExposeServices(typeof(IScheduledJobHandler))]
public class HttpProbeJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string PayloadSample = """{"Url":"https://example.com/health","TimeoutSeconds":10,"ExpectedStatusCode":200}""";

    public const string HttpClientName = "AbpAdminHttpProbe";

    public const string AllowIntranetTargetsConfigurationKey = "HttpProbe:AllowIntranetTargets";

    private const int DefaultTimeoutSeconds = 10;
    private const int MaxTimeoutSeconds = 60;

    private const int MaxErrorMessageLength = 2000;

    public string JobType => ScheduledJobConsts.HttpProbeJobType;

    public string DisplayNameKey => "ScheduledJobType:HttpProbe";

    private readonly IHttpRemoteService _httpRemoteService;
    private readonly ILocalEventBus _localEventBus;
    private readonly IClock _clock;
    private readonly IConfiguration _configuration;
    private readonly ILogger<HttpProbeJobHandler> _logger;

    public HttpProbeJobHandler(
        IHttpRemoteService httpRemoteService,
        ILocalEventBus localEventBus,
        IClock clock,
        IConfiguration configuration,
        ILogger<HttpProbeJobHandler> logger)
    {
        _httpRemoteService = httpRemoteService;
        _localEventBus = localEventBus;
        _clock = clock;
        _configuration = configuration;
        _logger = logger;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        var probe = ParsePayload(context.Payload);
        await EnsureTargetAllowedAsync(probe.Url);

        int? statusCode = null;
        string? error = null;
        try
        {
            using var response = await _httpRemoteService.SendAsync(
                HttpRequestBuilder.Get(probe.Url)
                    .SetHttpClientName(HttpClientName)
                    .SetTimeout(TimeSpan.FromSeconds(probe.TimeoutSeconds)),
                context.CancellationToken);
            if (response is null)
            {
                throw new InvalidOperationException("HttpRemoteService returned no response.");
            }

            statusCode = (int)response.StatusCode;

            if (IsSuccessful(probe, statusCode.Value))
            {
                _logger.LogInformation("HTTP probe succeeded for {Url} ({StatusCode}).", probe.Url, statusCode);
                return;
            }

            error = $"unexpected status code {(int)response.StatusCode} {response.ReasonPhrase}";
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            error = ex.Message.Truncate(MaxErrorMessageLength);
        }

        _logger.LogWarning("HTTP probe failed for {Url}: {Error}", probe.Url, error);
        await PublishFailureAsync(probe.Url, statusCode, error);

        throw new AbpException(
            $"HTTP 探活失败：{probe.Url}{(statusCode.HasValue ? $" → {statusCode}" : "（无响应）")}：{error}");
    }

    private async Task EnsureTargetAllowedAsync(string url)
    {
        var blockedHost = await SafeHttpUrl.GetBlockedHostAsync(
            url, _configuration, AllowIntranetTargetsConfigurationKey);
        if (blockedHost == null)
        {
            return;
        }

        const string error = "目标属于内网/保留地址，已被 SSRF 防线拒绝（内网部署可配置 HttpProbe:AllowIntranetTargets=true 放行）";
        _logger.LogWarning("HTTP probe target {Url} blocked by SSRF guard: {Host}.", url, blockedHost);
        await PublishFailureAsync(url, null, $"{error}（{blockedHost}）");

        throw new AbpException($"HTTP 探活失败：{url}：{error}（{blockedHost}）");
    }

    private static bool IsSuccessful(ProbePayload probe, int statusCode) =>
        probe.ExpectedStatusCode.HasValue
            ? statusCode == probe.ExpectedStatusCode
            : statusCode is >= 200 and < 300;

    private async Task PublishFailureAsync(string url, int? statusCode, string? error)
    {
        await _localEventBus.PublishAsync(new HttpProbeFailedEto
        {
            Url = url,
            StatusCode = statusCode,
            ErrorMessage = error,
            OccurredAt = _clock.Now,
        }, onUnitOfWorkComplete: false);
    }

    private static ProbePayload ParsePayload(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new AbpException($"缺少探活配置（Payload）。示例：{PayloadSample}");
        }

        ProbePayload probe;
        try
        {
            probe = JsonSerializer.Deserialize<ProbePayload>(payload, ProbeJsonOptions) ?? new ProbePayload();
        }
        catch (JsonException ex)
        {
            throw new AbpException($"探活配置（Payload）不是合法 JSON：{ex.Message}。示例：{PayloadSample}");
        }

        if (string.IsNullOrWhiteSpace(probe.Url)
            || !Uri.TryCreate(probe.Url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new AbpException($"探活配置的 Url 缺失或不是合法的 http(s) 绝对地址。示例：{PayloadSample}");
        }

        if (probe.ExpectedStatusCode is < 100 or > 599)
        {
            throw new AbpException($"探活配置的 ExpectedStatusCode 必须在 100~599 之间，当前为 {probe.ExpectedStatusCode}。");
        }

        return probe;
    }

    private static readonly JsonSerializerOptions ProbeJsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class ProbePayload
    {
        public string Url { get; set; } = default!;

        public int? TimeoutSecondsRaw { get; set; }

        public int TimeoutSeconds => TimeoutSecondsRaw is > 0
            ? Math.Min(TimeoutSecondsRaw.Value, MaxTimeoutSeconds)
            : DefaultTimeoutSeconds;

        public int? ExpectedStatusCode { get; set; }
    }
}
