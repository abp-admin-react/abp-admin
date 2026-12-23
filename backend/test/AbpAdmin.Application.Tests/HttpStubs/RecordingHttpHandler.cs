using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AbpAdmin.HttpStubs;

public abstract class RecordingHttpHandler : HttpMessageHandler
{
    public sealed record RecordedRequest(
        HttpMethod Method,
        Uri RequestUri,
        IReadOnlyDictionary<string, string> Form,
        string? Authorization,
        IReadOnlyDictionary<string, string> Headers);

    private readonly ConcurrentQueue<(HttpStatusCode Status, string Body, string ContentType)> _responses = new();
    private readonly ConcurrentQueue<Func<Exception>> _exceptionFactories = new();
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();

    public ConcurrentQueue<RecordedRequest> RecordedRequests => _requests;

    public void Enqueue(HttpStatusCode status, string body, string contentType = "application/json")
        => _responses.Enqueue((status, body, contentType));

    public void EnqueueException(Func<Exception> exceptionFactory) => _exceptionFactories.Enqueue(exceptionFactory);

    public void Reset()
    {
        _responses.Clear();
        _exceptionFactories.Clear();
        _requests.Clear();
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Enqueue(new RecordedRequest(
            request.Method,
            request.RequestUri!,
            await ReadFormAsync(request, cancellationToken),
            request.Headers.Authorization?.ToString(),
            request.Headers.ToDictionary(h => h.Key, h => string.Join(", ", h.Value))));

        if (_exceptionFactories.TryDequeue(out var exceptionFactory))
        {
            throw exceptionFactory();
        }

        if (!_responses.TryDequeue(out var canned))
        {
            throw new InvalidOperationException(
                $"{GetType().Name} 没有入队的 canned 响应——测试先 Enqueue 再触发请求。");
        }

        return new HttpResponseMessage(canned.Status)
        {
            Content = new StringContent(canned.Body, System.Text.Encoding.UTF8, canned.ContentType),
            RequestMessage = request
        };
    }

    private static async Task<Dictionary<string, string>> ReadFormAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>();
        if (request.Content == null)
        {
            return form;
        }

        var body = await request.Content.ReadAsStringAsync(cancellationToken);
        foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0)
            {
                continue;
            }

            form[Uri.UnescapeDataString(pair[..idx].Replace('+', ' '))] =
                Uri.UnescapeDataString(pair[(idx + 1)..].Replace('+', ' '));
        }

        return form;
    }
}

public sealed class RecordingConnectTokenHandler : RecordingHttpHandler
{
}

public sealed class RecordingTurnstileHandler : RecordingHttpHandler
{
}

public sealed class RecordingHttpProbeHandler : RecordingHttpHandler
{
}

public sealed class RecordingWebhookDeliveryHandler : RecordingHttpHandler
{
}
