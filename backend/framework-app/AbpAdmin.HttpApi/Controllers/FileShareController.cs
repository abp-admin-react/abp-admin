using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.HttpApi.ClientErrors;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace AbpAdmin.Controllers;

/// <summary>匿名下载分享文件。无效链接统一返回 404，限流返回 429 并提供重试时间。</summary>
[Route("api/app/file-share")]
[ClientErrorAudience(ClientErrorAudience.Public)]
public class FileShareController : AbpController
{
    private readonly Files.IFileShareAppService _fileShareAppService;

    public FileShareController(Files.IFileShareAppService fileShareAppService)
    {
        _fileShareAppService = fileShareAppService;
    }

    [HttpGet("by-token/{token}")]
    [AllowAnonymous]
    public async Task<IActionResult> DownloadByTokenAsync(string token)
    {
        try
        {
            var content = await _fileShareAppService.DownloadByTokenAsync(token);
            return File(
                content.GetStream(),
                content.ContentType ?? "application/octet-stream",
                content.FileName);
        }
        catch (BusinessException ex) when (ex is not AbpAdminOperationRateLimitingException)
        {
            return await ClientErrorActionResults.NotFoundAsync(HttpContext);
        }
    }
}
