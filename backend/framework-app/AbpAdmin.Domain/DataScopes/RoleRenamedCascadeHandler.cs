using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.DataScopes;

public class RoleRenamedCascadeHandler :
    IDistributedEventHandler<IdentityRoleNameChangedEto>,
    ITransientDependency
{
    private readonly IRepository<RoleDataScope, Guid> _roleDataScopeRepository;

    public RoleRenamedCascadeHandler(
        IRepository<RoleDataScope, Guid> roleDataScopeRepository)
    {
        _roleDataScopeRepository = roleDataScopeRepository;
    }

    [UnitOfWork]
    public virtual async Task HandleEventAsync(IdentityRoleNameChangedEto eventData)
    {
        if (string.IsNullOrWhiteSpace(eventData.OldName) || eventData.OldName == eventData.Name)
        {
            return;
        }

        var scopes = await _roleDataScopeRepository.GetListAsync(
            x => x.TenantId == eventData.TenantId && x.RoleName == eventData.OldName);
        foreach (var scope in scopes)
        {
            scope.ChangeRoleName(eventData.Name);
            await _roleDataScopeRepository.UpdateAsync(scope);
        }
    }
}
