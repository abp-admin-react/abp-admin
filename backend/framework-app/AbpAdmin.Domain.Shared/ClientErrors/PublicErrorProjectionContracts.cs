using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

public sealed record PublicErrorProjectionInput
{
    public string? InternalCode { get; init; }

    public IReadOnlyDictionary<string, object?>? ExceptionData { get; init; }

    public int? HttpStatusCode { get; init; }

    public string? CorrelationId { get; init; }

    public ClientErrorAudience Audience { get; init; } = ClientErrorAudience.Public;

    public int? RetryAfterSeconds { get; init; }

    public string? CultureName { get; init; }

    public AdminErrorEndpointRegistration? EndpointRegistration { get; init; }
}

public sealed record PublicValidationErrorItem
{
    public required string Message { get; init; }

    public required IReadOnlyList<string> Members { get; init; }
}

public sealed record PublicErrorProjectionResult
{
    public string? PublicCode { get; init; }

    public required PublicErrorKind Kind { get; init; }

    public required string Message { get; init; }

    public IReadOnlyDictionary<string, object?> Data { get; init; } = new Dictionary<string, object?>();

    public IReadOnlyList<PublicValidationErrorItem> ValidationErrors { get; init; } = [];

    public int? RetryAfterSeconds { get; init; }

    public string? CorrelationId { get; init; }
}

public interface IClientErrorProjectionCore
{
    PublicErrorProjectionResult Project(PublicErrorProjectionInput input);
}
