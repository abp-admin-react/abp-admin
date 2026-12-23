using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AbpAdmin.Collection.Data;

public class CollectionDbContextFactory : IDesignTimeDbContextFactory<CollectionDbContext>
{
    public CollectionDbContext CreateDbContext(string[] args)
    {
        var options = DesignTimeDbContextOptions.CreateWithHistorySchema<CollectionDbContext>(CollectionConsts.SchemaHistoryTable);
        return new CollectionDbContext(options);
    }
}
