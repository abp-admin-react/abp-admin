using System.Collections.Generic;

namespace AbpAdmin.RateLimiting;

public class OperationRateLimitingContext
{
    public string? Parameter { get; set; }

    public Dictionary<string, object?> ExtraProperties { get; set; } = new();
}
