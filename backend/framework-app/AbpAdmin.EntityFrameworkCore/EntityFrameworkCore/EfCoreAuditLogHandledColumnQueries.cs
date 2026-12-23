using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.AuditLogs;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.AuditLogging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.EntityFrameworkCore;

public class EfCoreAuditLogHandledColumnQueries : IAuditLogHandledColumnQueries, ITransientDependency
{
    private readonly IDbContextProvider<AbpAdminDbContext> _dbContextProvider;

    public EfCoreAuditLogHandledColumnQueries(IDbContextProvider<AbpAdminDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public Expression<Func<AuditLog, bool>> IsHandled =>
        x => EF.Property<DateTime?>(x, AuditLogHandleConsts.HandledAtPropertyName) != null;

    public IQueryable<AuditLog> ApplyUnhandled(IQueryable<AuditLog> queryable)
        => queryable.Where(x => EF.Property<DateTime?>(x, AuditLogHandleConsts.HandledAtPropertyName) == null);

    public async Task<List<AuditLogHandledState>> GetStatesAsync(IReadOnlyCollection<Guid> auditLogIds)
    {
        if (auditLogIds.Count == 0)
        {
            return new List<AuditLogHandledState>();
        }

        var dbContext = await _dbContextProvider.GetDbContextAsync();
        return await dbContext.Set<AuditLog>().AsNoTracking()
            .Where(x => auditLogIds.Contains(x.Id))
            .Select(x => new AuditLogHandledState
            {
                AuditLogId = x.Id,
                HandledAt = EF.Property<DateTime?>(x, AuditLogHandleConsts.HandledAtPropertyName),
                HandledByUserId = EF.Property<Guid?>(x, AuditLogHandleConsts.HandledByUserIdPropertyName),
                HandledByName = EF.Property<string>(x, AuditLogHandleConsts.HandledByNamePropertyName),
                HandledNote = EF.Property<string>(x, AuditLogHandleConsts.HandledNotePropertyName)
            })
            .ToListAsync();
    }
}
