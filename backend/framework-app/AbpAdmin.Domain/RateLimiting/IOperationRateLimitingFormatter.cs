using System;

namespace AbpAdmin.RateLimiting;

public interface IOperationRateLimitingFormatter
{
    string FormatWindowDescription(TimeSpan duration, int maxCount);
}
