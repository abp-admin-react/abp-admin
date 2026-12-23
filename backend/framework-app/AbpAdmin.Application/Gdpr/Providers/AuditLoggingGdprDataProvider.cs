using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.AuditLogging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Identity;
using Volo.Abp.Json;
using Volo.Abp.Uow;

namespace AbpAdmin.Gdpr.Providers;

public class AuditLoggingGdprDataProvider(
    IAuditLogRepository auditLogRepository,
    IIdentitySecurityLogRepository securityLogRepository,
    IIdentityUserRepository userRepository,
    IDistributedEventBus distributedEventBus,
    IJsonSerializer jsonSerializer) :
    IDistributedEventHandler<GdprUserDataRequestedEto>,
    ITransientDependency
{
    public const string ProviderName = "AuditLogging";

    private const int MaxRecordCount = 100;

    [UnitOfWork]
    public virtual async Task HandleEventAsync(GdprUserDataRequestedEto eventData)
    {
        var user = await userRepository.FindAsync(eventData.UserId);
        if (user == null)
        {
            return;
        }

        var auditLogs = await auditLogRepository.GetListAsync(
            sorting: nameof(AuditLog.ExecutionTime) + " DESC",
            maxResultCount: MaxRecordCount,
            skipCount: 0,
            userName: user.UserName);

        var securityLogs = await securityLogRepository.GetListAsync(
            sorting: nameof(IdentitySecurityLog.CreationTime) + " DESC",
            maxResultCount: MaxRecordCount,
            skipCount: 0,
            userName: user.UserName);

        var payload = new
        {
            AuditLogs = auditLogs.Select(x => new
            {
                x.ExecutionTime,
                x.ApplicationName,
                x.HttpMethod,
                x.Url,
                x.HttpStatusCode,
                x.ClientIpAddress,
                x.CorrelationId
            }),
            SecurityLogs = securityLogs.Select(x => new
            {
                x.CreationTime,
                x.Action,
                x.Identity,
                x.ClientIpAddress,
                x.BrowserInfo
            })
        };

        await distributedEventBus.PublishAsync(eventData.Prepared(ProviderName, jsonSerializer.Serialize(payload)));
    }
}
