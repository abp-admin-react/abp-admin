using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AbpAdmin.RealTime;

public interface IRealTimeNotifier
{
    Task NotifyUserAsync(Guid userId, RealTimeMessage message, CancellationToken cancellationToken = default);

    Task NotifyUsersAsync(IEnumerable<Guid> userIds, RealTimeMessage message, CancellationToken cancellationToken = default);

    Task NotifyTenantAsync(Guid? tenantId, RealTimeMessage message, CancellationToken cancellationToken = default);
}

public class RealTimeMessage
{
    public string Name { get; set; } = default!;

    public object? Payload { get; set; }
}

public static class RealTimeMessageNames
{
    public const string Notification = "ReceiveNotification";
    public const string AccessChanged = "AccessChanged";
    public const string EmployeeDirectoryChanged = "EmployeeDirectoryChanged";
    public const string JobCompleted = "ReceiveJobCompleted";
}
