using System;
using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

public sealed record PublicErrorDefinition
{
    public required string InternalCode { get; init; }

    public required string PublicCode { get; init; }

    public required Type ResourceType { get; init; }

    public required string MessageKey { get; init; }

    public IReadOnlyList<PublicErrorParameterDefinition> AllowedParameters { get; init; } = [];

    public IReadOnlyList<PublicErrorValidationRule> ValidationRules { get; init; } = [];

    public required PublicErrorKind Kind { get; init; }

    public IReadOnlyList<int> PublicHttpStatuses { get; init; } = [];
}

public sealed record PublicErrorParameterDefinition
{
    public required string Name { get; init; }

    public required PublicErrorParameterSource Source { get; init; }

    public string? SourceKey { get; init; }

    public required PublicErrorParameterValueType ValueType { get; init; }

    public int? MaxLength { get; init; }

    public long? MinValue { get; init; }

    public long? MaxValue { get; init; }

    public bool CanReturnToClient { get; init; }
}

public enum PublicErrorParameterSource
{
    ExceptionData,

    CorrelationId,

    RetryAfterSeconds,
}

public enum PublicErrorParameterValueType
{
    String,

    Int32,

    Int64,

    Boolean,
}

public sealed record PublicErrorValidationRule
{
    public required string PublicFieldName { get; init; }

    public required PublicValidationRuleKind RuleKind { get; init; }

    public required string MessageKey { get; init; }
}

public enum PublicValidationRuleKind
{
    Required,

    StringLength,

    Range,

    Format,

    Unique,
}
