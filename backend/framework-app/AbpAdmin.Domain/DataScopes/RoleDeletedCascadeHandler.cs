using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Identity;

namespace AbpAdmin.DataScopes;

public class RoleDeletedCascadeHandler :
    ILocalEventHandler<EntityDeletedEventData<IdentityRole>>,
    ITransientDependency
{
    private readonly IRepository<RoleDataScope, Guid> _roleDataScopeRepository;

    public RoleDeletedCascadeHandler(
        IRepository<RoleDataScope, Guid> roleDataScopeRepository)
    {
        _roleDataScopeRepository = roleDataScopeRepository;
    }

    public virtual async Task HandleEventAsync(EntityDeletedEventData<IdentityRole> eventData)
    {
        var roleName = eventData.Entity.Name;
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return;
        }

        var scopes = await _roleDataScopeRepository.GetListAsync(
            x => x.TenantId == eventData.Entity.TenantId && x.RoleName == roleName);
        foreach (var scope in scopes)
        {
            await _roleDataScopeRepository.DeleteAsync(scope);
        }
    }
}
