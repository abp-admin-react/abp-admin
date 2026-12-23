using System;

namespace AbpAdmin.OperationLogs;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class OperationLogAttribute : Attribute
{
    public OperationLogAttribute(string type, string subType)
    {
        Type = type;
        SubType = subType;
    }

    public string Type { get; }

    public string SubType { get; }

    public string? BizNo { get; init; }

    public string? Success { get; init; }

    public string? Fail { get; init; }
}
