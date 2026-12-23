using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Volo.Abp.AuditLogging;

namespace AbpAdmin.AuditLogs;

public static class AuditLogQueryExtensions
{
    public static Expression<Func<AuditLog, bool>> IsErrorPredicate()
        => x => (x.HttpStatusCode.HasValue && (int)x.HttpStatusCode.Value >= 400)
                || !string.IsNullOrEmpty(x.Exceptions);

    internal static GridQueryDefinition<AuditLog> Grid(IAuditLogHandledColumnQueries handled, IQueryable<AuditLog> source)
    {
        var errors = handled.ApplyUnhandled(source).Where(IsErrorPredicate());
        return new GridQueryDefinition<AuditLog>()
            .Field("executionTime", x => x.ExecutionTime)
            .SearchableField("userName", x => x.UserName)
            .SearchableField("httpMethod", x => x.HttpMethod)
            .SearchableField("url", x => x.Url)
            .Field("httpStatusCode", x => x.HttpStatusCode)
            .SearchableField("correlationId", x => x.CorrelationId)
            .Field("executionDuration", x => x.ExecutionDuration)
            .Field("isHandled", handled.IsHandled)
            .Field("unhandledError", x => errors.Any(error => error.Id == x.Id))
            .Field("hasException", x => !string.IsNullOrEmpty(x.Exceptions));
    }

    public static IQueryable<AuditLog> ApplyUnhandledErrorFilters(
        this IQueryable<AuditLog> queryable,
        GetAuditLogListInput input,
        IAuditLogHandledColumnQueries handledColumnQueries)
    {
        var filter = BuildListFilter(input);
        return filter(handledColumnQueries.ApplyUnhandled(queryable).Where(IsErrorPredicate()));
    }

    private static Func<IQueryable<AuditLog>, IQueryable<AuditLog>> BuildListFilter(GetAuditLogListInput input)
    {
        var httpMethod = input.HttpMethod;
        var url = input.Url;
        var userName = input.UserName;
        var applicationName = input.ApplicationName;
        var correlationId = input.CorrelationId;

        return query => query
            .WhereIf(input.StartTime.HasValue, x => x.ExecutionTime >= input.StartTime)
            .WhereIf(input.EndTime.HasValue, x => x.ExecutionTime <= input.EndTime)
            .WhereIf(input.HasException == true, x => x.Exceptions != null && x.Exceptions != string.Empty)
            .WhereIf(input.HasException == false, x => x.Exceptions == null || x.Exceptions == string.Empty)
            .WhereIf(!string.IsNullOrEmpty(httpMethod), x => x.HttpMethod == httpMethod)
            .WhereIf(!string.IsNullOrEmpty(url), x => x.Url != null && x.Url.Contains(url!))
            .WhereIf(!string.IsNullOrEmpty(userName), x => x.UserName == userName)
            .WhereIf(!string.IsNullOrEmpty(applicationName), x => x.ApplicationName == applicationName)
            .WhereIf(!string.IsNullOrEmpty(correlationId), x => x.CorrelationId == correlationId)
            .WhereIf(input.HttpStatusCode > (HttpStatusCode)0, x => x.HttpStatusCode == (int?)input.HttpStatusCode);
    }

    public static async Task<long> GetUnhandledErrorCountAsync(
        this IAuditLogRepository repository,
        GetAuditLogListInput input,
        IAuditLogHandledColumnQueries handledColumnQueries)
    {
        var queryable = await repository.GetQueryableAsync();
        return await repository.AsyncExecuter.CountAsync(
            queryable.ApplyUnhandledErrorFilters(input, handledColumnQueries));
    }

    public static async Task<List<AuditLog>> GetUnhandledErrorListByKeysetAsync(
        this IAuditLogRepository repository,
        GetAuditLogListInput input,
        int maxResultCount,
        Guid afterId,
        IAuditLogHandledColumnQueries handledColumnQueries)
    {
        var queryable = await repository.GetQueryableAsync();
        var errors = queryable.ApplyUnhandledErrorFilters(input, handledColumnQueries);
        return await repository.AsyncExecuter.ToListAsync(errors.TakeExportBatch(afterId, maxResultCount));
    }

    public static Task<List<AuditLog>> GetListByInputAsync(
        this IAuditLogRepository repository,
        GetAuditLogListInput input,
        int maxResultCount,
        int skipCount,
        Guid? afterId = null)
        => afterId == null
            ? repository.GetListAsync(
                input.Sorting,
                maxResultCount,
                skipCount,
                input.StartTime,
                input.EndTime,
                input.HttpMethod,
                input.Url,
                userName: input.UserName,
                applicationName: input.ApplicationName,
                correlationId: input.CorrelationId,
                hasException: input.HasException,
                httpStatusCode: input.HttpStatusCode)
            : GetListByKeysetAsync(repository, input, maxResultCount, afterId.Value);

    public static Task<long> GetCountByInputAsync(
        this IAuditLogRepository repository,
        GetAuditLogListInput input)
        => repository.GetCountAsync(
            input.StartTime,
            input.EndTime,
            input.HttpMethod,
            input.Url,
            userName: input.UserName,
            applicationName: input.ApplicationName,
            correlationId: input.CorrelationId,
            hasException: input.HasException,
            httpStatusCode: input.HttpStatusCode);

    private static async Task<List<AuditLog>> GetListByKeysetAsync(
        IAuditLogRepository repository,
        GetAuditLogListInput input,
        int maxResultCount,
        Guid afterId)
    {
        var filter = BuildListFilter(input);
        var queryable = await repository.GetQueryableAsync();
        return await repository.AsyncExecuter.ToListAsync(filter(queryable).TakeExportBatch(afterId, maxResultCount));
    }

    internal static IQueryable<AuditLog> TakeExportBatch(this IQueryable<AuditLog> queryable, Guid afterId, int maxResultCount)
        => queryable.Where(x => x.Id < afterId).OrderByDescending(x => x.Id).Take(maxResultCount);
}
