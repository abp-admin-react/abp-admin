using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.AuditLogging;

namespace AbpAdmin.AuditLogs;

public interface IAuditLogHandledColumnQueries
{
    Expression<Func<AuditLog, bool>> IsHandled { get; }

    IQueryable<AuditLog> ApplyUnhandled(IQueryable<AuditLog> queryable);

    Task<List<AuditLogHandledState>> GetStatesAsync(IReadOnlyCollection<Guid> auditLogIds);
}

public class AuditLogHandledState
{
    public Guid AuditLogId { get; init; }

    public DateTime? HandledAt { get; init; }

    public Guid? HandledByUserId { get; init; }

    public string? HandledByName { get; init; }

    public string? HandledNote { get; init; }

    public bool IsHandled => HandledAt != null;
}
