using System;
using Xunit;

namespace AbpAdmin.Storage.Tests.TestInfrastructure;

public sealed class RequiresEnvFactAttribute : FactAttribute
{
    public RequiresEnvFactAttribute(string environmentVariableName)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(environmentVariableName)))
        {
            Skip = $"SKIPPED: 环境变量 {environmentVariableName} 未配置";
        }
    }
}
