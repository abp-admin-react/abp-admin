using System.Reflection;
using System.Runtime.CompilerServices;
using Shouldly;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AbpAdmin.EntityFrameworkCore;

internal static class TestPgAssemblyInitializer
{
    [ModuleInitializer]
    internal static void Initialize() => AbpAdminTestPg.TrySetHostOverrideEnvVar();
}

public class TestPgAssemblyContractTests
{
    [Fact]
    public void Assembly_Must_Disable_Test_Parallelization()
    {
        var behavior = typeof(TestPgAssemblyContractTests).Assembly
            .GetCustomAttribute<CollectionBehaviorAttribute>();
        behavior.ShouldNotBeNull();
        behavior.DisableTestParallelization.ShouldBeTrue();
    }
}
