using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using AbpAdmin.RealTime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.SignalR;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IRealTimeNotifier))]
public class SignalRRealTimeNotifier : IRealTimeNotifier, ITransientDependency
{
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly IConfiguration _configuration;
    private readonly EmployeeRegistry _employees;
    private readonly ICurrentTenant _tenant;

    public ILogger<SignalRRealTimeNotifier> Logger { get; set; } = NullLogger<SignalRRealTimeNotifier>.Instance;

    public SignalRRealTimeNotifier(
        IHubContext<NotificationHub> hubContext,
        IConfiguration configuration,
        EmployeeRegistry employees,
        ICurrentTenant tenant)
    {
        _hubContext = hubContext;
        _configuration = configuration;
        _employees = employees;
        _tenant = tenant;
    }

    public virtual async Task NotifyUserAsync(Guid userId, RealTimeMessage message, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled())
        {
            return;
        }

        try
        {
            if (await _employees.CurrentVersionAsync(userId, _tenant.Id) is not { } version) return;
            await _hubContext.Clients
                .Group(SignalRGroups.Employee(userId, version))
                .SendCoreAsync(message.Name, message.Payload == null ? [] : [message.Payload], cancellationToken);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Real-time push failed. User={UserId} Message={Message}", userId, message.Name);
        }
    }

    public virtual async Task NotifyUsersAsync(IEnumerable<Guid> userIds, RealTimeMessage message, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled())
        {
            return;
        }

        try
        {
            await _hubContext.Clients
                .Users(userIds.Select(id => id.ToString()).ToList())
                .SendAsync(message.Name, message.Payload, cancellationToken);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Real-time push failed. Message={Message}", message.Name);
        }
    }

    public virtual async Task NotifyTenantAsync(Guid? tenantId, RealTimeMessage message, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled())
        {
            return;
        }

        try
        {
            await _hubContext.Clients
                .Group(SignalRGroups.Tenant(tenantId))
                .SendAsync(message.Name, message.Payload, cancellationToken);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Real-time push failed. Tenant={TenantId} Message={Message}", tenantId, message.Name);
        }
    }

    private bool IsEnabled()
    {
        return _configuration.GetValue("SignalR:Enabled", true);
    }
}
