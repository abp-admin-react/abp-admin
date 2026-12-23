using System;
using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

public static class ClientErrorCodes
{
    public const string AuthenticationRequired = "Client:AuthenticationRequired";

    public const string Forbidden = "Client:Forbidden";

    public const string ValidationFailed = "Client:ValidationFailed";

    public const string NotFound = "Client:NotFound";

    public const string RateLimited = "Client:RateLimited";

    public const string Conflict = "Client:Conflict";

    public const string OperationFailed = "Client:OperationFailed";

    public const string Unexpected = "Client:Unexpected";

    public const string SafeFallbackMessage = "An error occurred. Please try again.";
}

public enum PublicErrorKind
{
    Business,
    Validation,
    Authentication,
    Forbidden,
    NotFound,
    RateLimited,
    Conflict,
    Server,
}

public static class ClientErrorKindMapping
{
    private static readonly Dictionary<string, PublicErrorKind> CodeToKind = new()
    {
        [ClientErrorCodes.AuthenticationRequired] = PublicErrorKind.Authentication,
        [ClientErrorCodes.Forbidden] = PublicErrorKind.Forbidden,
        [ClientErrorCodes.ValidationFailed] = PublicErrorKind.Validation,
        [ClientErrorCodes.NotFound] = PublicErrorKind.NotFound,
        [ClientErrorCodes.RateLimited] = PublicErrorKind.RateLimited,
        [ClientErrorCodes.Conflict] = PublicErrorKind.Conflict,
        [ClientErrorCodes.OperationFailed] = PublicErrorKind.Business,
        [ClientErrorCodes.Unexpected] = PublicErrorKind.Server,
    };

    public static PublicErrorKind GetKind(string code)
    {
        return CodeToKind.TryGetValue(code, out var kind) ? kind : PublicErrorKind.Business;
    }

    public static bool TryGetKind(string code, out PublicErrorKind kind)
    {
        return CodeToKind.TryGetValue(code, out kind);
    }

    public static void Validate()
    {
        foreach (var (code, kind) in CodeToKind)
        {
            if (string.IsNullOrEmpty(code))
            {
                throw new InvalidOperationException("Client error code cannot be null or empty.");
            }

        }
    }
}

public static class ManagementCompatibilityDataWhitelist
{
    public static class RateLimiting
    {
        public const string RetryAfterSeconds = "RetryAfterSeconds";

        public static readonly IReadOnlyList<string> ApprovedFields = [RetryAfterSeconds];
    }

    public static class ImageProcessingBusy
    {
        public static readonly IReadOnlyList<string> ApprovedFields = [];
    }

    public static class FileUploadRejection
    {
        public const string FileName = "fileName";
        public const string Reason = "reason";

        public static readonly IReadOnlyList<string> ApprovedFields = [FileName, Reason];
    }
}

public static class ClientErrorFieldNames
{
    public const string CorrelationId = "correlationId";

    public const string RetryAfterSeconds = "retryAfterSeconds";

    public const string Code = "code";

    public const string Message = "message";

    public const string Details = "details";

    public const string Data = "data";

    public const string ValidationErrors = "validationErrors";

    public const string Members = "members";
}
