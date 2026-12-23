using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.Controllers;

[Route("api/identity/roles/{id:guid}/permissions")]
[ClientErrorAudience(ClientErrorAudience.AdminCompatibility)]
[Authorize(IdentityPermissions.Roles.ManagePermissions)]
public class RolePermissionController(IRolePermissionAppService permissions, IUnitOfWorkManager units) : AbpAdminController
{
    [HttpGet]
    [UnitOfWork(IsDisabled = true)]
    public async Task<RolePermissionListResultDto> GetAsync(Guid id, [FromQuery, Required] string expectedRoleName)
    {
        using var read = units.Begin(requiresNew: true, isTransactional: true);
        var result = await permissions.GetAsync(id, expectedRoleName);
        await read.CompleteAsync(HttpContext.RequestAborted);
        return result;
    }

    [HttpPut]
    public Task UpdateAsync(Guid id, [FromBody] UpdateRolePermissionsDto input)
        => permissions.UpdateAsync(id, input);
}

/// <summary>专用入口只接收个人授权差量。旧版整表请求继续走原有的并集语义。</summary>
[Route("api/identity/users/{id:guid}/direct-permissions")]
[ClientErrorAudience(ClientErrorAudience.AdminCompatibility)]
[Authorize(IdentityPermissions.Users.ManagePermissions)]
public class DirectUserPermissionController(IRolePermissionAppService permissions) : AbpAdminController
{
    [HttpPut]
    public Task UpdateAsync(Guid id, [FromBody] Volo.Abp.PermissionManagement.UpdatePermissionsDto input)
        => permissions.UpdateDirectUserAsync(id, input);
}
