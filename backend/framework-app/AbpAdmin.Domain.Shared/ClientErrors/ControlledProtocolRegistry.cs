using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

public sealed record ControlledProtocolRegistration
{
    public required string ExitId { get; init; }

    public required ErrorProtocol Protocol { get; init; }

    public string? HttpMethod { get; init; }

    public string? RoutePrefix { get; init; }

    public string? ProducerType { get; init; }

    public string? Notes { get; init; }
}

public interface IControlledProtocolRegistry
{
    ErrorProtocol? DefaultProtocol => ErrorProtocol.AbpEnvelope;

    IReadOnlyCollection<ControlledProtocolRegistration> GetAll();

    ControlledProtocolRegistration? FindMatch(string? httpMethod, string path);
}

public static class ControlledProtocolPathPrefixes
{
    public const string Api = "api";

    public const string Connect = "connect";

    public const string TokenGatewayV1 = "v1";

    public const string SignalRHubs = "signalr-hubs";
}
