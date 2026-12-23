using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

public sealed class RoleRenamedClaimsCacheHandler(DepartmentRoleSessionHandler sessions)
    : IDistributedEventHandler<IdentityRoleNameChangedEto>, ITransientDependency
{
    public Task HandleEventAsync(IdentityRoleNameChangedEto eventData) =>
        string.IsNullOrWhiteSpace(eventData.OldName) || eventData.OldName == eventData.Name
            ? Task.CompletedTask
            : sessions.ScheduleRenameAsync(eventData.TenantId, eventData.Id);
}
