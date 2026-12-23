using Volo.Abp.Modularity;

namespace AbpAdmin;

public abstract class AbpAdminDomainTestBase<TStartupModule> : AbpAdminTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{

}
