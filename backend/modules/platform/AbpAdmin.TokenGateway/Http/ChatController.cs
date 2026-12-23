using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using System.Text;
using System.Text.Json.Nodes;
using AbpAdmin.TokenGateway.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AbpAdmin.TokenGateway.Http;

[Route("v1")]
public class ChatController(KeyStore keys, ChatBilling billing, IUpstream upstream,
    IOptions<TokenGatewayOptions> options, IWebHostEnvironment env, ILogger<ChatController> log) : GatewayControllerBase
{
    public const int MaxChatBodyBytes = 2_000_000;

    [HttpGet("models")]
    public Task<IActionResult> Models() => Run(async () =>
    {
        await keys.ResolveAsync(Bearer(), allowSession: false);
        var data = options.Value.EffectiveAliases.Select(a => new { id = a.Alias, @object = "model", owned_by = "harnessbot" });
        return Ok(new { @object = "list", data });
    }, log);

    [HttpPost("chat/completions")]
    [Microsoft.AspNetCore.Mvc.RequestSizeLimit(MaxChatBodyBytes)]
    public async Task Completions()
    {
        ChatTicket? ticket = null;
        var started = false;
        long prompt = 0, completion = 0, seenChars = 0;
        var gotUsage = false;
        try
        {
            var user = await keys.ResolveAsync(Bearer(), allowSession: false);
            var request = await JsonNode.ParseAsync(Request.Body, cancellationToken: HttpContext.RequestAborted) as JsonObject
                          ?? throw GatewayException.BadRequest("body 必须是 JSON 对象");
            var fault = DevFault(env, Request.Headers[DevFaultHeader].FirstOrDefault());
            if (fault == GatewayErrorCodes.RateLimited) throw GatewayException.RateLimited();
            ticket = await billing.BeginAsync(user, request, Request.Headers["X-HB-Bot"].FirstOrDefault());
            if (fault == GatewayErrorCodes.UpstreamUnavailable) throw GatewayException.UpstreamUnavailable();

            using var resp = await upstream.SendAsync(ticket.UpstreamBody, HttpContext.RequestAborted);
            if (!resp.IsSuccessStatusCode)
            {
                log.LogWarning("gateway upstream status {Status} alias {Alias} model {Model}", (int)resp.StatusCode, ticket.Alias.Alias, ticket.Alias.Model);
                throw UpstreamErrors.FromStatus((int)resp.StatusCode);
            }

            var isStream = ticket.UpstreamBody["stream"] is System.Text.Json.Nodes.JsonValue streamValue
                           && streamValue.TryGetValue<bool>(out var streamFlag) && streamFlag;
            if (!isStream)
            {
                var json = JsonNode.Parse(await resp.Content.ReadAsStringAsync(HttpContext.RequestAborted)) as JsonObject
                           ?? throw GatewayException.UpstreamUnavailable();
                if (UpstreamErrors.FromBody(json) is { } bodyError) throw bodyError;
                var (p, c) = ReadUsage(json);
                Scrub(json, ticket.Alias.Alias, ticket.ResponseId);
                await billing.SettleAsync(ticket, p, c);
                ticket = null;
                Response.ContentType = "application/json";
                await Response.WriteAsync(json.ToJsonString(), HttpContext.RequestAborted);
                return;
            }

            Response.ContentType = "text/event-stream";
            Response.Headers.CacheControl = "no-cache";
            started = true;
            using var idleCts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
            var idleTimeout = TimeSpan.FromSeconds(Math.Max(30, options.Value.Upstream.TimeoutSeconds));
            using var reader = new StreamReader(await resp.Content.ReadAsStreamAsync(HttpContext.RequestAborted), Encoding.UTF8);
            while (true)
            {
                idleCts.CancelAfter(idleTimeout);
                var line = await reader.ReadLineAsync(idleCts.Token);
                if (line is null) break;
                idleCts.CancelAfter(System.Threading.Timeout.InfiniteTimeSpan);
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                var payload = line[5..].Trim();
                if (payload == "[DONE]")
                {
                    await Response.WriteAsync("data: [DONE]\n\n", HttpContext.RequestAborted);
                    break;
                }
                if (JsonNode.Parse(payload) is not JsonObject chunk) continue;
                if (UpstreamErrors.FromBody(chunk) is { } chunkError) throw chunkError;
                if (chunk["usage"] is JsonObject)
                {
                    (prompt, completion) = ReadUsage(chunk);
                    gotUsage = true;
                }
                if (chunk["choices"] is JsonArray choices)
                    foreach (var ch in choices)
                        seenChars += ch?["delta"]?["content"]?.ToString().Length ?? 0;
                Scrub(chunk, ticket.Alias.Alias, ticket.ResponseId);
                await Response.WriteAsync($"data: {chunk.ToJsonString()}\n\n", HttpContext.RequestAborted);
                await Response.Body.FlushAsync(HttpContext.RequestAborted);
            }
            if (!gotUsage)
            {
                prompt = ChatBilling.EstimatePromptTokens(ticket.UpstreamBody);
                completion = (seenChars + 1) / 2;
            }
            await billing.SettleAsync(ticket, prompt, completion);
            ticket = null;
        }
        catch (Exception e)
        {
            if (ticket is not null)
            {
                try
                {
                    if (started && seenChars > 0)
                    {
                        var promptEst = gotUsage ? prompt : ChatBilling.EstimatePromptTokens(ticket.UpstreamBody);
                        var completionEst = gotUsage ? completion : (seenChars + 1) / 2;
                        await billing.SettleAbortedAsync(ticket, promptEst, completionEst);
                    }
                    else
                    {
                        await billing.FailAsync(ticket);
                    }
                }
                catch (Exception failEx)
                {
                    log.LogError(failEx, "gateway chat fail-unfreeze failed");
                }
            }
            if (HttpContext.RequestAborted.IsCancellationRequested) return;
            var ge = UpstreamErrors.FromException(e);
            if (e is not GatewayException) log.LogError(e, "gateway chat failed");
            if (started)
            {
                var frame = new System.Text.Json.Nodes.JsonObject
                {
                    ["error"] = new System.Text.Json.Nodes.JsonObject { ["code"] = ge.Code, ["message"] = ge.Message },
                };
                await Response.WriteAsync("data: " + frame.ToJsonString() + "\n\n", HttpContext.RequestAborted);
                return;
            }
            await Error(ge).ExecuteResultAsync(ControllerContext);
        }
    }

    public const string DevFaultHeader = "X-HB-Dev-Fault";

    internal static string? DevFault(IHostEnvironment env, string? header)
    {
        if (!env.IsDevelopment() || string.IsNullOrWhiteSpace(header)) return null;
        return header.Trim().ToUpperInvariant() switch
        {
            GatewayErrorCodes.UpstreamUnavailable => GatewayErrorCodes.UpstreamUnavailable,
            GatewayErrorCodes.RateLimited => GatewayErrorCodes.RateLimited,
            _ => null,
        };
    }

    private static (long Prompt, long Completion) ReadUsage(JsonObject o) =>
        (o["usage"]?["prompt_tokens"]?.GetValue<long>() ?? 0, o["usage"]?["completion_tokens"]?.GetValue<long>() ?? 0);

    internal static void Scrub(JsonObject o, string alias, string responseId)
    {
        o["model"] = alias;
        foreach (var k in o.ToArray())
        {
            if (!AllowedResponseFields.Contains(k.Key)) o.Remove(k.Key);
        }
        if (o["id"] is not null) o["id"] = responseId;
    }

    private static readonly HashSet<string> AllowedResponseFields = new(StringComparer.Ordinal)
    {
        "id", "object", "created", "model", "choices", "usage",
    };
}
