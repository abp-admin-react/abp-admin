using Volo.Abp.Application;
using Volo.Abp.Modularity;

namespace AbpAdmin.Ledger.Integration.Contracts;

[DependsOn(typeof(AbpDddApplicationContractsModule))]
public class AbpAdminLedgerIntegrationContractsModule : AbpModule
{
}
