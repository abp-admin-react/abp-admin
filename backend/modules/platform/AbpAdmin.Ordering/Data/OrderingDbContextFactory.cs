using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AbpAdmin.Ordering.Data;

public class OrderingDbContextFactory : IDesignTimeDbContextFactory<OrderingDbContext>
{
    public OrderingDbContext CreateDbContext(string[] args)
    {
        var options = DesignTimeDbContextOptions.CreateWithHistorySchema<OrderingDbContext>(OrderingConsts.SchemaHistoryTable);
        return new OrderingDbContext(options);
    }
}
