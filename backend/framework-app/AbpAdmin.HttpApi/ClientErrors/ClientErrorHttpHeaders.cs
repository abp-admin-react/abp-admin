using Microsoft.AspNetCore.Http;

namespace AbpAdmin.HttpApi.ClientErrors;

internal static class ClientErrorHttpHeaders
{
    internal const int MaxRetryAfterSeconds = 86400;

    internal static void ApplyRetryAfter(HttpResponse response, int? retryAfterSeconds)
    {
        if (retryAfterSeconds is not int seconds || seconds < 0)
        {
            return;
        }

        if (seconds > MaxRetryAfterSeconds)
        {
            seconds = MaxRetryAfterSeconds;
        }

        response.Headers.RetryAfter = seconds.ToString();
    }
}
