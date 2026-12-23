using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace AbpAdmin.TokenGateway.Core;

public sealed record ChatTicket(Guid User, Guid Reservation, AliasOption Alias, string? Bot, JsonObject UpstreamBody, string ResponseId);

public class ChatBilling(Wallet wallet, UsageLog usage, IOptions<TokenGatewayOptions> options)
{
    public const int MaxInflightPerUser = 4;
    private readonly ConcurrentDictionary<Guid, int> _inflight = new();

    public async Task<ChatTicket> BeginAsync(Guid user, JsonObject request, string? bot)
    {
        var o = options.Value;
        var aliasName = request["model"]?.GetValue<string>();
        var alias = o.EffectiveAliases.FirstOrDefault(a => a.Alias == aliasName)
                    ?? o.EffectiveAliases.First(a => a.Alias == o.DefaultAlias);

        if (_inflight.AddOrUpdate(user, 1, (_, n) => n + 1) > MaxInflightPerUser)
        {
            Done(user);
            throw GatewayException.RateLimited();
        }

        try
        {
            long maxTokens;
            if (request["max_tokens"] is null)
            {
                maxTokens = alias.DefaultMaxTokens;
            }
            else if (request["max_tokens"] is System.Text.Json.Nodes.JsonValue mv && mv.TryGetValue<int>(out var mt) && mt >= 1)
            {
                maxTokens = mt;
            }
            else
            {
                throw GatewayException.BadRequest("max_tokens 必须是正整数");
            }
            var body = (JsonObject)request.DeepClone();
            body["model"] = alias.Model;
            body["max_tokens"] = maxTokens;
            body.Remove("user");
            bool? stream = body["stream"] is { } streamNode
                ? (streamNode is System.Text.Json.Nodes.JsonValue sv && sv.TryGetValue<bool>(out var streamFlag)
                    ? streamFlag
                    : throw GatewayException.BadRequest("stream 必须是布尔"))
                : null;
            if (stream == true)
                body["stream_options"] = new JsonObject { ["include_usage"] = true };

            var estimate = Cost(alias, EstimatePromptTokens(request), maxTokens);
            var reservation = await wallet.ReserveAsync(user, Math.Max(1, estimate), alias.Alias);
            try
            {
                return new ChatTicket(user, reservation, alias, bot, body, "hb-" + Guid.NewGuid().ToString("N")[..24]);
            }
            catch
            {
                await wallet.ReleaseAsync(user, reservation);
                throw;
            }
        }
        catch
        {
            Done(user);
            throw;
        }
    }

    public async Task<long> SettleAsync(ChatTicket t, long promptTokens, long completionTokens)
    {
        var charged = await wallet.SettleAsync(t.User, t.Reservation, Cost(t.Alias, promptTokens, completionTokens));
        await usage.AddAsync(t.User, t.Alias.Alias, t.Bot, promptTokens, completionTokens, charged, true);
        Done(t.User);
        return charged;
    }

    public async Task FailAsync(ChatTicket t)
    {
        Done(t.User);
        await wallet.ReleaseAsync(t.User, t.Reservation);
        await usage.AddAsync(t.User, t.Alias.Alias, t.Bot, 0, 0, 0, false);
    }

    public async Task<long> SettleAbortedAsync(ChatTicket t, long promptTokens, long completionTokens)
    {
        var charged = await wallet.SettleAsync(t.User, t.Reservation, Cost(t.Alias, promptTokens, completionTokens));
        await usage.AddAsync(t.User, t.Alias.Alias, t.Bot, promptTokens, completionTokens, charged, false);
        Done(t.User);
        return charged;
    }

    private void Done(Guid user) => _inflight.AddOrUpdate(user, 0, (_, n) => Math.Max(0, n - 1));

    internal static long Cost(AliasOption a, long prompt, long completion) =>
        (long)Math.Ceiling(prompt * a.PromptRate + completion * a.CompletionRate);

    internal static long EstimatePromptTokens(JsonObject request)
    {
        long chars = 0;
        if (request["messages"] is JsonArray msgs)
            foreach (var m in msgs)
                chars += m?.ToJsonString().Length ?? 0;
        long otherChars = 0;
        foreach (var kv in request)
        {
            if (kv.Key == "messages") continue;
            otherChars += kv.Value?.ToJsonString().Length ?? 0;
        }
        return (chars + otherChars + 1) / 2 + 16;
    }
}
