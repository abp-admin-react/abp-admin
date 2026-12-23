using System.Threading.Tasks;

namespace AbpAdmin.AuditLogs;

public interface IAuditLogExcelBuilder
{
    Task<long> CountAsync(GetAuditLogListInput input);

    Task<byte[]> BuildAsync(GetAuditLogListInput input, int maxResultCount);
}
