using System;

namespace AbpAdmin.ClientErrors;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class ClientErrorAudienceAttribute : Attribute
{
    public ClientErrorAudienceAttribute(ClientErrorAudience audience)
    {
        Audience = audience;
    }

    public ClientErrorAudience Audience { get; }
}
