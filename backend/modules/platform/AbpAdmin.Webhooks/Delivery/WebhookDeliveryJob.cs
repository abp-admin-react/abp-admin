using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using AbpAdmin.Http;
using HttpAgent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace AbpAdmin.Webhooks.Delivery;

public class WebhookDeliveryJob : AsyncBackgroundJob<WebhookDeliveryJobArgs>, ITransientDependency
{
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(AbpAdminWebhooksConsts.DeliveryTimeoutSeconds);

    // 外部约束：HttpAgent 按 RetryIntervals 长度确定重试次数。修改风险：增加退避档位也会增加发送次数。
    private static readonly TimeSpan[] RetryBackoffs = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    private static readonly HttpStatusCode[] RetryableStatusCodes =
    [
        HttpStatusCode.RequestTimeout,
        HttpStatusCode.TooManyRequests,
        HttpStatusCode.InternalServerError,
        HttpStatusCode.BadGateway,
        HttpStatusCode.ServiceUnavailable,
        HttpStatusCode.GatewayTimeout,
    ];

    private readonly IServiceProvider _serviceProvider;
    private readonly IHttpRemoteService _httpRemoteService;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IClock _clock;
    private readonly IConfiguration _configuration;

    public new ILogger<WebhookDeliveryJob> Logger { get; set; } = NullLogger<WebhookDeliveryJob>.Instance;

    public WebhookDeliveryJob(
        IServiceProvider serviceProvider,
        IHttpRemoteService httpRemoteService,
        IUnitOfWorkManager unitOfWorkManager,
        IClock clock,
        IConfiguration configuration)
    {
        _serviceProvider = serviceProvider;
        _httpRemoteService = httpRemoteService;
        _unitOfWorkManager = unitOfWorkManager;
        _clock = clock;
        _configuration = configuration;
    }

    public override async Task ExecuteAsync(WebhookDeliveryJobArgs args)
    {
        using (_serviceProvider.GetRequiredService<ICurrentTenant>().Change(args.TenantId))
        {
            var recordRepository = _serviceProvider.GetRequiredService<IRepository<WebhookSendRecord, Guid>>();
            var subscriptionRepository = _serviceProvider.GetRequiredService<IRepository<WebhookSubscription, Guid>>();

            var subscription = await subscriptionRepository.FindAsync(args.SubscriptionId);
            if (subscription == null || !subscription.IsActive)
            {
                await SaveResultAsync(recordRepository, args, succeeded: false, statusCode: null,
                    responseBody: "subscription removed or paused", attemptCount: 1);
                return;
            }

            var blockedHost = await SafeHttpUrl.GetBlockedHostAsync(
                subscription.WebhookUri, _configuration,
                AbpAdminWebhooksConsts.AllowIntranetTargetsConfigurationKey);
            if (blockedHost != null)
            {
                Logger.LogError(
                    "Webhook delivery blocked for {Uri}: target host {Host} is an intranet/reserved address (SSRF guard).",
                    subscription.WebhookUri, blockedHost);
                await SaveResultAsync(recordRepository, args, succeeded: false, statusCode: null,
                    responseBody: $"blocked: target host {blockedHost} is an intranet/reserved address (SSRF guard)",
                    attemptCount: 1);
                return;
            }

            var timestamp = new DateTimeOffset(_clock.Now).ToUnixTimeSeconds().ToString();
            var signature = ComputeSignature(subscription.Secret, timestamp, args.Payload);

            // 外部约束：HttpAgent 的 OnRetry 从首次重试开始计数。修改风险：忽略首发会少记一次投递。
            var attempts = 1;
            HttpResponseMessage? response = null;
            bool succeeded;
            int? statusCode;
            string responseBody;
            try
            {
                var sent = await _httpRemoteService.SendAsync(BuildDeliveryRequest(
                    subscription.WebhookUri, args, timestamp, signature,
                    ctx =>
                    {
                        attempts = ctx.Attempt + 1;
                        Logger.LogWarning(ctx.Exception,
                            "Webhook delivery attempt {Attempt} failed for {Uri} ({Reason}), retrying.",
                            ctx.Attempt, subscription.WebhookUri,
                            ctx.IsExceptionRetry ? ctx.Exception?.Message : $"{(int?)ctx.StatusCode} {ctx.StatusCode}");
                    }));
                if (sent is null)
                {
                    throw new InvalidOperationException("HttpRemoteService returned no response.");
                }
                response = sent;

                statusCode = (int)response.StatusCode;
                succeeded = statusCode is >= 200 and < 300;
                responseBody = await ReadBoundedAsync(response.Content);
                if (!succeeded)
                {
                    Logger.LogError("Webhook delivery failed after {Attempt} attempts for {Uri}: {StatusCode}.",
                        attempts, subscription.WebhookUri, statusCode);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Webhook delivery failed after {Attempt} attempts for {Uri}.",
                    attempts, subscription.WebhookUri);
                succeeded = false;
                statusCode = null;
                responseBody = "no response (network error)";
            }
            finally
            {
                response?.Dispose();
            }

            await SaveResultAsync(recordRepository, args, succeeded, statusCode, responseBody, attempts);
        }
    }

    private static HttpRequestBuilder BuildDeliveryRequest(
        string uri, WebhookDeliveryJobArgs args, string timestamp, string signature,
        Action<HttpRetryContext> onRetry)
    {
        return HttpRequestBuilder.Post(uri)
            .SetHttpClientName(WebhookDeliveryHttpClientExtensions.ClientName)
            .SetTimeout(HttpTimeout)
            .SetContent(args.Payload, "application/json")
            .WithHeader("X-AbpAdmin-Event", args.EventName)
            .WithHeader("X-AbpAdmin-Timestamp", timestamp)
            .WithHeader("X-AbpAdmin-Signature", signature)
            .SetRetry(options => options
                .SetRetryIntervals(RetryBackoffs)
                .AddRetryStatusCodes(RetryableStatusCodes)
                .SetOnRetry(onRetry));
    }

    private static async Task<string> ReadBoundedAsync(HttpContent content)
    {
        await using var stream = await content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);
        var buffer = new char[AbpAdminWebhooksConsts.MaxResponseBodyLength + 1];
        var read = await reader.ReadAsync(buffer, 0, buffer.Length);
        return new string(buffer, 0, read);
    }

    private async Task SaveResultAsync(
        IRepository<WebhookSendRecord, Guid> recordRepository,
        WebhookDeliveryJobArgs args,
        bool succeeded,
        int? statusCode,
        string responseBody,
        int attemptCount)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true);
        var record = await recordRepository.GetAsync(args.SendRecordId);
        record.SetResult(succeeded, statusCode, responseBody, attemptCount, _clock.Now);
        await recordRepository.UpdateAsync(record);
        await uow.CompleteAsync();
    }

    private static string ComputeSignature(string secret, string timestamp, string body)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var bytes = Encoding.UTF8.GetBytes($"{timestamp}.{body}");
        return Convert.ToHexString(hmac.ComputeHash(bytes)).ToLowerInvariant();
    }
}

public static class WebhookDeliveryHttpClientExtensions
{
    public const string ClientName = "AbpAdminWebhookDelivery";

    public static IServiceCollection AddWebhookDeliveryHttpClient(this IServiceCollection services)
    {
        _ = services.AddHttpClient(ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => SafeHttpUrl.CreateNoRedirectPrimaryHandler());
        return services;
    }
}
