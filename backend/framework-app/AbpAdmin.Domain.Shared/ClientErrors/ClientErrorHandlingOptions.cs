using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

public class ClientErrorHandlingOptions
{
    public const string SectionName = "ClientErrorHandling";

    public string? FallbackCulture { get; set; }

    public bool IncludeCorrelationId { get; set; } = true;

    public int MaxPublicMessageLength { get; set; } = 1000;

    public int MaxValidationErrors { get; set; } = 20;

    public int MaxPublicParameterLength { get; set; } = 256;
}

public static class ClientErrorHandlingLimits
{
    public const int AbsoluteMaxPublicMessageLength = 4000;

    public const int AbsoluteMaxValidationErrors = 100;

    public const int AbsoluteMaxPublicParameterLength = 1024;
}

public static class ClientErrorCultures
{
    public static readonly IReadOnlyList<string> Supported = ["zh-Hans", "zh-Hant", "en"];
}

public interface IClientStaticResource;
