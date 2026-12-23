using System;

namespace AbpAdmin.ClientErrors;

public sealed record PublicErrorExitCombination
{
    public string? PublicCode { get; init; }

    public required PublicErrorKind Kind { get; init; }

    public required int HttpStatus
    {
        get => _httpStatus;
        init
        {
            if (value < 400)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(HttpStatus),
                    "HTTP status must be >= 400 (error exit). HTTP 200 result items use ClientFailureDto contract separately.");
            }
            _httpStatus = value;
        }
    }
    private readonly int _httpStatus;
}

public static class PublicErrorExitContract
{
    public static bool IsAllowed(PublicErrorExitCombination combination)
    {
        if (combination is null)
        {
            return false;
        }

        try
        {
            ValidateCore(combination);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static void Validate(PublicErrorExitCombination combination)
    {
        if (combination is null)
        {
            throw new ArgumentNullException(nameof(combination));
        }

        ValidateCore(combination);
    }

    private static void ValidateCore(PublicErrorExitCombination combination)
    {
        var status = combination.HttpStatus;
        var kind = combination.Kind;
        var code = combination.PublicCode;

        if (status < 400)
        {
            throw new ArgumentException(
                $"HTTP status must be >= 400 (error exit), got {status}. " +
                "HTTP 200 result items use ClientFailureDto contract separately.",
                nameof(combination));
        }

        if (code is not null && ClientErrorKindMapping.GetKind(code) != kind)
        {
            throw new ArgumentException(
                $"Base public code '{code}' kind mismatch: expected {ClientErrorKindMapping.GetKind(code)}, got {kind}.",
                nameof(combination));
        }

        if (status == 401)
        {
            if (kind != PublicErrorKind.Authentication)
            {
                throw new ArgumentException(
                    $"HTTP 401 only allows Authentication kind, got {kind}.",
                    nameof(combination));
            }
            if (code is not null && code != ClientErrorCodes.AuthenticationRequired)
            {
                throw new ArgumentException(
                    $"HTTP 401 public code must be null or '{ClientErrorCodes.AuthenticationRequired}', got '{code}'.",
                    nameof(combination));
            }
        }

        if (status == 403)
        {
            if (kind == PublicErrorKind.Authentication)
            {
                throw new ArgumentException(
                    "HTTP 403 disallows Authentication kind (use Forbidden or Business instead).",
                    nameof(combination));
            }
            if (kind != PublicErrorKind.Business && kind != PublicErrorKind.Forbidden)
            {
                throw new ArgumentException(
                    $"HTTP 403 only allows Business or Forbidden kind, got {kind}.",
                    nameof(combination));
            }
        }

        if (status == 429)
        {
            if (kind != PublicErrorKind.RateLimited)
            {
                throw new ArgumentException(
                    $"HTTP 429 only allows RateLimited kind, got {kind}.",
                    nameof(combination));
            }
            if (code is not null && code != ClientErrorCodes.RateLimited)
            {
                throw new ArgumentException(
                    $"HTTP 429 public code must be null or '{ClientErrorCodes.RateLimited}', got '{code}'.",
                    nameof(combination));
            }
        }

        if (kind == PublicErrorKind.Authentication && status != 401)
        {
            throw new ArgumentException(
                $"Authentication kind requires HTTP 401, got {status}.",
                nameof(combination));
        }
        if (kind == PublicErrorKind.Forbidden && status != 403)
        {
            throw new ArgumentException(
                $"Forbidden kind requires HTTP 403, got {status}.",
                nameof(combination));
        }
        if (kind == PublicErrorKind.RateLimited && status != 429)
        {
            throw new ArgumentException(
                $"RateLimited kind requires HTTP 429, got {status}.",
                nameof(combination));
        }

        if (kind == PublicErrorKind.Validation && status != 400)
        {
            throw new ArgumentException(
                $"Validation kind requires HTTP 400, got {status}.",
                nameof(combination));
        }
        if (kind == PublicErrorKind.NotFound && status != 404)
        {
            throw new ArgumentException(
                $"NotFound kind requires HTTP 404, got {status}.",
                nameof(combination));
        }
        if (kind == PublicErrorKind.Conflict && status != 409)
        {
            throw new ArgumentException(
                $"Conflict kind requires HTTP 409, got {status}.",
                nameof(combination));
        }

        if (kind == PublicErrorKind.Server && (status < 500 || status > 599))
        {
            throw new ArgumentException(
                $"Server kind requires HTTP 5xx, got {status}.",
                nameof(combination));
        }

        if (kind == PublicErrorKind.Business && (status < 400 || status > 599))
        {
            throw new ArgumentException(
                $"Business kind requires HTTP 4xx or 5xx, got {status}.",
                nameof(combination));
        }
    }
}
