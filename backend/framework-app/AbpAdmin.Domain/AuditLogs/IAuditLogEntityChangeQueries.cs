using System;
using System.Threading.Tasks;
using Volo.Abp.AuditLogging;

namespace AbpAdmin.AuditLogs;

public interface IAuditLogEntityChangeQueries
{
    Task<EntityChange?> FindWithPropertiesAsync(Guid entityChangeId);
}
