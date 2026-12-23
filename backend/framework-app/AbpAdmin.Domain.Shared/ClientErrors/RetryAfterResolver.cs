namespace AbpAdmin.ClientErrors;

public static class RetryAfterResolver
{
    public static int? Resolve(int? headerValue, int? bodyValue)
    {
        if (headerValue.HasValue && headerValue.Value >= 0)
        {
            return headerValue.Value;
        }

        if (bodyValue.HasValue && bodyValue.Value >= 0)
        {
            return bodyValue.Value;
        }

        return null;
    }

    public static bool IsValid(int? value)
    {
        return value.HasValue && value.Value >= 0;
    }

    public static bool ShouldShowCountdown(int? value)
    {
        return value.HasValue && value.Value >= 0 && value.Value <= 86400;
    }
}
