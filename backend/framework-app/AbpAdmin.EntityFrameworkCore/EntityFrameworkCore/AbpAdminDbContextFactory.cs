using Microsoft.EntityFrameworkCore.Design;

namespace AbpAdmin.EntityFrameworkCore;

public class AbpAdminDbContextFactory : IDesignTimeDbContextFactory<AbpAdminDbContext>
{
    public AbpAdminDbContext CreateDbContext(string[] args)
    {
        AbpAdminEfCoreEntityExtensionMappings.Configure();
        var options = DesignTimeDbContextOptions.Create<AbpAdminDbContext>();
        return new AbpAdminDbContext(options);
    }
}
