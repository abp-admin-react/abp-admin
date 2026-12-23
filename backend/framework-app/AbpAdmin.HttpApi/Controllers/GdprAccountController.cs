using System.Threading.Tasks;
using AbpAdmin.Gdpr;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc;

namespace AbpAdmin.Controllers;

/// <summary>通过 DELETE 请求体确认密码并删除本人账户。</summary>
[Route("api/app/gdpr-request")]
[Authorize]
public class GdprAccountController : AbpController
{
    private readonly IGdprRequestAppService _gdprRequestAppService;

    public GdprAccountController(IGdprRequestAppService gdprRequestAppService)
    {
        _gdprRequestAppService = gdprRequestAppService;
    }

    /// <summary>
    /// 删除当前用户账户（需密码确认）。
    /// 先匿名化再删除，个人数据请求记录一并清除。
    /// </summary>
    [HttpDelete("current-user-account")]
    public async Task<IActionResult> DeleteCurrentUserAccountAsync([FromBody] DeleteAccountInput input)
    {
        await _gdprRequestAppService.DeleteCurrentUserAccountAsync(input);
        return NoContent();
    }
}
