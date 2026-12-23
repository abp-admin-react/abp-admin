using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Tracing;

namespace AbpAdmin.OperationLogs;

public class OperationLogActionFilter : IAsyncActionFilter, ITransientDependency
{
    private static readonly ConcurrentDictionary<ActionDescriptor, OperationLogAttribute?> AttributeCache = new();

    private readonly OperationLogCommitter _committer;
    private readonly ICorrelationIdProvider _correlationIdProvider;
    private readonly IReadOnlyDictionary<string, IOperationLogParseFunction> _parseFunctions;
    private readonly ILogger<OperationLogActionFilter> _logger;

    public OperationLogActionFilter(
        OperationLogCommitter committer,
        ICorrelationIdProvider correlationIdProvider,
        IEnumerable<IOperationLogParseFunction> parseFunctions,
        ILogger<OperationLogActionFilter> logger)
    {
        _committer = committer;
        _correlationIdProvider = correlationIdProvider;
        _parseFunctions = parseFunctions
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var attribute = AttributeCache.GetOrAdd(
            context.ActionDescriptor,
            static descriptor => ResolveAttribute(descriptor));

        if (attribute == null)
        {
            await next();
            return;
        }

        OperationLogScope.Begin();

        var stopwatch = Stopwatch.StartNew();
        ActionExecutedContext? executed = null;
        Exception? pipelineException = null;
        try
        {
            executed = await next();
        }
        catch (Exception ex)
        {
            pipelineException = ex;
            throw;
        }
        finally
        {
            stopwatch.Stop();
            await RecordAsync(context, executed, pipelineException, attribute, stopwatch.Elapsed);
        }
    }

    private static OperationLogAttribute? ResolveAttribute(ActionDescriptor descriptor)
    {
        if (descriptor is not ControllerActionDescriptor controllerDescriptor)
        {
            return null;
        }

        return controllerDescriptor.MethodInfo.GetCustomAttribute<OperationLogAttribute>()
               ?? controllerDescriptor.ControllerTypeInfo.GetCustomAttribute<OperationLogAttribute>();
    }

    private async Task RecordAsync(
        ActionExecutingContext context,
        ActionExecutedContext? executed,
        Exception? pipelineException,
        OperationLogAttribute attribute,
        TimeSpan elapsed)
    {
        try
        {
            var actionException = executed is { Exception: not null, ExceptionHandled: false }
                ? executed.Exception
                : null;
            var failure = pipelineException ?? actionException;

            var statusCode = (executed?.Result as IStatusCodeActionResult)?.StatusCode;
            var success = failure == null && statusCode is null or >= 200 and < 400;

            var arguments = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var argument in context.ActionArguments)
            {
                arguments[argument.Key] = argument.Value;
            }
            var returnValue = executed?.Result switch
            {
                ObjectResult objectResult => objectResult.Value,
                _ => null,
            };

            var subType = await OperationLogTemplates.RenderAsync(attribute.SubType, arguments, _parseFunctions, returnValue)
                          ?? attribute.SubType;
            var template = success ? attribute.Success : attribute.Fail
                ?? $"{attribute.Type}-{subType} 失败：{{{{_error}}}}";

            var http = context.HttpContext.Request;
            await _committer.WriteAsync(new OperationLogEntry
            {
                Type = attribute.Type,
                SubType = subType,
                BizId = await OperationLogTemplates.RenderAsync(attribute.BizNo, arguments, _parseFunctions, returnValue),
                Action = await OperationLogTemplates.RenderAsync(
                    template,
                    arguments,
                    _parseFunctions,
                    returnValue,
                    failure?.Message,
                    attribute.Type,
                    subType),
                Success = success,
                ErrorMessage = failure?.Message,
                RequestMethod = http.Method,
                RequestUrl = http.Path.ToString(),
                ClientIpAddress = context.HttpContext.Connection.RemoteIpAddress?.ToString(),
                UserAgent = http.Headers.UserAgent.ToString(),
                CorrelationId = _correlationIdProvider.Get(),
                Duration = (int)elapsed.TotalMilliseconds,
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "记录操作日志失败：{Url}", context.HttpContext.Request.Path);
        }
    }
}
