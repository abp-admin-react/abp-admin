using System;

namespace AbpAdmin.OperationLogs;

[AttributeUsage(AttributeTargets.Property)]
public sealed class OperationLogFieldAttribute : Attribute
{
    public OperationLogFieldAttribute(string displayName)
    {
        DisplayName = displayName;
    }

    public string DisplayName { get; }
}
