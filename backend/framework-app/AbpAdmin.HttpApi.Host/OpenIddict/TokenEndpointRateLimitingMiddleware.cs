using System;
using System.IO;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.HttpApi.ClientErrors;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace AbpAdmin.OpenIddict;

public class TokenEndpointRateLimitingMiddleware
{
    private const string TokenEndpointPath = "/connect/token";
    private const string PasswordGrantType = "password";

    private readonly RequestDelegate _next;

    // 外部约束：OpenIddict 忽略大小写且只接受一个尾斜杠。修改风险：严格匹配会漏记请求，移除所有尾斜杠会让无效请求耗尽共享配额。
    internal static bool IsTokenEndpointPath(PathString path)
    {
        var value = path.Value;
        if (value is null)
        {
            return false;
        }

        if (value.Length > 1 && value[^1] == '/')
        {
            value = value[..^1];
        }

        return value.Equals(TokenEndpointPath, StringComparison.OrdinalIgnoreCase);
    }

    public TokenEndpointRateLimitingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsPost(context.Request.Method) &&
            IsTokenEndpointPath(context.Request.Path) &&
            context.Request.HasFormContentType)
        {
            var checker = context.RequestServices.GetRequiredService<IOperationRateLimitingChecker>();

            if (await TryRejectRateLimitedAsync(
                    context, checker, OperationRateLimitingPolicyNames.TokenEndpoint, parameter: null))
            {
                return;
            }

            IFormCollection form;
            try
            {
                form = await context.Request.ReadFormAsync();
            }
            catch (Exception ex) when (ex is BadHttpRequestException or InvalidDataException)
            {
                await WriteInvalidRequestAsync(context);
                return;
            }

            if (string.Equals(form["grant_type"].ToString(), PasswordGrantType, StringComparison.OrdinalIgnoreCase))
            {
                if (await TryRejectRateLimitedAsync(
                        context, checker, OperationRateLimitingPolicyNames.Login, form["username"].ToString()))
                {
                    return;
                }
            }
        }

        await _next(context);
    }

    private static async Task<bool> TryRejectRateLimitedAsync(
        HttpContext context,
        IOperationRateLimitingChecker checker,
        string policyName,
        string? parameter)
    {
        try
        {
            await checker.CheckAsync(policyName, parameter);
            return false;
        }
        catch (AbpAdminOperationRateLimitingException exception)
        {
            int? retryAfter = null;
            if (exception.Data.Contains("RetryAfterSeconds") &&
                double.TryParse(exception.Data["RetryAfterSeconds"]?.ToString(), out var retryAfterSeconds))
            {
                retryAfter = (int)Math.Ceiling(retryAfterSeconds);
            }

            var dispatcher = context.RequestServices.GetRequiredService<ClientErrorHttpDispatcher>();
            await dispatcher.WriteKnownAsync(
                context,
                ClientErrorCodes.RateLimited,
                StatusCodes.Status429TooManyRequests,
                retryAfterSeconds: retryAfter);
            return true;
        }
    }

    private static Task WriteInvalidRequestAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsJsonAsync(new
        {
            error = "invalid_request",
            error_description = "The token request could not be read.",
        });
    }
}
