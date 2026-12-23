using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AbpAdmin.Ledger.Data;

public class LedgerDbContextFactory : IDesignTimeDbContextFactory<LedgerDbContext>
{
    public LedgerDbContext CreateDbContext(string[] args)
    {
        var options = DesignTimeDbContextOptions.Create<LedgerDbContext>(LedgerConsts.SchemaHistoryTable);
        return new LedgerDbContext(options);
    }
}
