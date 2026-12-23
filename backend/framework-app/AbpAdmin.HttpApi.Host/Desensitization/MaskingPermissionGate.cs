using System;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Authorization.Permissions;

namespace AbpAdmin.Desensitization;

public class MaskingPermissionGate : ISingletonDependency
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<MaskingPermissionGate> _logger;

    public MaskingPermissionGate(IHttpContextAccessor httpContextAccessor, ILogger<MaskingPermissionGate> logger)
    {
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public bool IsPlaintextAllowed(string? permission)
    {
        if (string.IsNullOrEmpty(permission))
        {
            return false;
        }

        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext?.RequestServices == null)
        {
            return false;
        }

        var cacheKey = "__masking_plaintext:" + permission;
        if (httpContext.Items.TryGetValue(cacheKey, out var cached) && cached is bool cachedResult)
        {
            return cachedResult;
        }

        var result = CheckPermission(httpContext, permission, cacheKey);
        httpContext.Items[cacheKey] = result;
        return result;
    }

    private bool CheckPermission(HttpContext httpContext, string permission, string cacheKey)
    {
        try
        {
            var permissionChecker = httpContext.RequestServices.GetService<IPermissionChecker>();
            if (permissionChecker == null)
            {
                return false;
            }

            return permissionChecker.IsGrantedAsync(permission).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            var errorKey = cacheKey + ":error";
            if (!httpContext.Items.ContainsKey(errorKey))
            {
                httpContext.Items[errorKey] = true;
                _logger.LogWarning(ex, "脱敏明文权限判定失败，本请求按无权限处理（保持脱敏）：{Permission}", permission);
            }

            return false;
        }
    }
}
