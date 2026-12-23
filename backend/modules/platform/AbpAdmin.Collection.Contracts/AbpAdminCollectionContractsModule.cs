using Volo.Abp.Application;
using Volo.Abp.Modularity;

namespace AbpAdmin.Collection.Contracts;

[DependsOn(typeof(AbpDddApplicationContractsModule))]
public class AbpAdminCollectionContractsModule : AbpModule
{
}
