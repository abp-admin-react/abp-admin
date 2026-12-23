using System;

namespace AbpAdmin.RateLimiting;

[AttributeUsage(AttributeTargets.Parameter)]
public class RateLimitingParameterAttribute : Attribute
{
}
