using System;

namespace AbpAdmin.RateLimiting;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class PreventDuplicateSubmitAttribute : Attribute
{
    public int IntervalSeconds { get; }

    public PreventDuplicateSubmitScope Scope { get; set; } = PreventDuplicateSubmitScope.User;

    public string? ArgumentName { get; set; }

    public bool DeleteKeyOnException { get; set; } = true;

    public PreventDuplicateSubmitAttribute(int intervalSeconds = 5)
    {
        IntervalSeconds = intervalSeconds;
    }
}
