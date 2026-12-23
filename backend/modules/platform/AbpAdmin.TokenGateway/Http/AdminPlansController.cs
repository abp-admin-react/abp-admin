using AbpAdmin.TokenGateway.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.TokenGateway.Http;

[ApiController]
[Authorize(TokenGatewayPermissions.Plans.Manage)]
[Route("api/token-gateway/admin/plans")]
[ApiExplorerSettings(GroupName = "token-gateway")]
public class AdminPlansController(PlanCatalog plans, ICurrentTenant currentTenant) : ControllerBase
{
    private void EnsureHostSide()
    {
        if (currentTenant.Id != null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.HostSideOnly);
        }
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        EnsureHostSide();
        return Ok(new { items = await plans.AllAsync(includeInactive: true) });
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] PlanPatch patch)
    {
        EnsureHostSide();
        try
        {
            return Ok(await plans.UpdateAsync(id, patch));
        }
        catch (GatewayException e)
        {
            return GatewayControllerBase.Error(e);
        }
    }
}
