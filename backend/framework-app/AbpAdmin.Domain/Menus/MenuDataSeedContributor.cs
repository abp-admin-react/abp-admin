using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace AbpAdmin.Menus;

public class MenuDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly MenuManager _menuManager;

    public MenuDataSeedContributor(MenuManager menuManager)
    {
        _menuManager = menuManager;
    }

    [UnitOfWork]
    public virtual Task SeedAsync(DataSeedContext context)
    {
        if (context.TenantId == null)
        {
            return _menuManager.SeedHostTemplateAsync();
        }

        return _menuManager.UpgradeTenantTemplateAsync(context.TenantId.Value);
    }
}
