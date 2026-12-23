using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.AuditLogs;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.AuditLogging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.EntityFrameworkCore;

public class EfCoreAuditLogEntityChangeQueries : IAuditLogEntityChangeQueries, ITransientDependency
{
    private readonly IDbContextProvider<AbpAdminDbContext> _dbContextProvider;

    public EfCoreAuditLogEntityChangeQueries(IDbContextProvider<AbpAdminDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public async Task<EntityChange?> FindWithPropertiesAsync(Guid entityChangeId)
    {
        var dbContext = await _dbContextProvider.GetDbContextAsync();
        return await dbContext.Set<EntityChange>().AsNoTracking()
            .Include(c => c.PropertyChanges)
            .FirstOrDefaultAsync(c => c.Id == entityChangeId);
    }
}
