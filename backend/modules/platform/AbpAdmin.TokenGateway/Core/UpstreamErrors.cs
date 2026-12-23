using System.Text.Json.Nodes;

namespace AbpAdmin.TokenGateway.Core;

public static class UpstreamErrors
{
    public static GatewayException FromStatus(int status) =>
        status == 429 ? GatewayException.RateLimited() : GatewayException.UpstreamUnavailable();

    public static GatewayException? FromBody(JsonObject body) =>
        body["error"] is { } error ? FromErrorObject(error) : null;

    private static GatewayException FromErrorObject(JsonNode error)
    {
        var tag = error is JsonObject o
            ? $"{o["code"]} {o["type"]}".ToLowerInvariant()
            : "";
        return tag.Contains("rate_limit") || tag.Contains("429")
            ? GatewayException.RateLimited()
            : GatewayException.UpstreamUnavailable();
    }

    public static GatewayException FromException(Exception e) => e switch
    {
        GatewayException g => g,
        OperationCanceledException or System.Text.Json.JsonException or HttpRequestException or IOException => GatewayException.UpstreamUnavailable(),
        _ => GatewayException.Internal(),
    };
}
