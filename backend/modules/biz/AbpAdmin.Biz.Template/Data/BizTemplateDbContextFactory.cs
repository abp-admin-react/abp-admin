using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AbpAdmin.Biz.Template.Data;

public class BizTemplateDbContextFactory : IDesignTimeDbContextFactory<BizTemplateDbContext>
{
    public BizTemplateDbContext CreateDbContext(string[] args)
    {
        var options = DesignTimeDbContextOptions.Create<BizTemplateDbContext>(BizTemplateConsts.SchemaHistoryTable);
        return new BizTemplateDbContext(options);
    }
}
