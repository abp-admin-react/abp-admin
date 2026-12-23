using System;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Gdpr;
using AbpAdmin.HttpApi.ClientErrors;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace AbpAdmin.Controllers;

/// <summary>使用一次性令牌下载个人数据。</summary>
[Route("api/app/gdpr-request")]
[ClientErrorAudience(ClientErrorAudience.Public)]
public class GdprDownloadController : AbpController
{
    private readonly IGdprRequestAppService _gdprRequestAppService;

    public GdprDownloadController(IGdprRequestAppService gdprRequestAppService)
    {
        _gdprRequestAppService = gdprRequestAppService;
    }

    /// <summary>匿名下载个人数据。无效令牌和数据未就绪均返回 404。</summary>
    [HttpGet("download")]
    [AllowAnonymous]
    [DisableAuditing]
    public async Task<IActionResult> DownloadAsync([FromQuery] Guid requestId, [FromQuery] string token)
    {
        try
        {
            var content = await _gdprRequestAppService.DownloadAsync(requestId, token);
            return File(
                content.GetStream(),
                content.ContentType ?? "application/zip",
                content.FileName);
        }
        catch (BusinessException ex) when (ex is not AbpAdminOperationRateLimitingException)
        {
            return await ClientErrorActionResults.NotFoundAsync(HttpContext);
        }
    }
}
