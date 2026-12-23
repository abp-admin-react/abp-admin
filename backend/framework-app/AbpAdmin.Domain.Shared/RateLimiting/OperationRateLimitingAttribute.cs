using System;

namespace AbpAdmin.RateLimiting;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public class OperationRateLimitingAttribute : Attribute
{
    public string PolicyName { get; }

    public OperationRateLimitingAttribute(string policyName)
    {
        PolicyName = policyName;
    }
}
