using System.Runtime.CompilerServices;

namespace AbpAdmin.HttpApiHost;

internal static class TestPgAssemblyInitializer
{
    [ModuleInitializer]
    internal static void Initialize() => AbpAdminTestPg.TrySetHostOverrideEnvVar();
}
