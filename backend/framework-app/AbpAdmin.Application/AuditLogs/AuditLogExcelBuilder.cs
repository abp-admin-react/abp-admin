using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using MiniExcelLibs;
using Volo.Abp.AuditLogging;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.AuditLogs;

public class AuditLogExcelBuilder : IAuditLogExcelBuilder, ITransientDependency
{
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IAuditLogHandledColumnQueries _handledColumnQueries;

    public AuditLogExcelBuilder(
        IAuditLogRepository auditLogRepository,
        IAuditLogHandledColumnQueries handledColumnQueries)
    {
        _auditLogRepository = auditLogRepository;
        _handledColumnQueries = handledColumnQueries;
    }

    public virtual Task<long> CountAsync(GetAuditLogListInput input)
    {
        if (input.Grid != null)
            return CountGridAsync(input.Grid);

        if (input.UnhandledErrorOnly == true)
        {
            return _auditLogRepository.GetUnhandledErrorCountAsync(input, _handledColumnQueries);
        }

        return _auditLogRepository.GetCountByInputAsync(input);
    }

    private async Task<long> CountGridAsync(GridQueryInput input)
    {
        var rows = await _auditLogRepository.GetQueryableAsync();
        return await _auditLogRepository.AsyncExecuter.LongCountAsync(
            AuditLogQueryExtensions.Grid(_handledColumnQueries, rows).Filter(rows, input));
    }

    public virtual async Task<byte[]> BuildAsync(GetAuditLogListInput input, int maxResultCount)
    {
        var logs = new List<AuditLog>();
        var afterId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

        IQueryable<AuditLog>? gridRows = null;
        if (input.Grid != null)
        {
            var source = await _auditLogRepository.GetQueryableAsync();
            gridRows = AuditLogQueryExtensions.Grid(_handledColumnQueries, source).Filter(source, input.Grid);
        }

        while (logs.Count < maxResultCount)
        {
            var remaining = maxResultCount - logs.Count;
            var currentBatchSize = Math.Min(AuditLogExportConsts.ExcelBatchSize, remaining);

            var batch = gridRows != null
                ? await _auditLogRepository.AsyncExecuter.ToListAsync(gridRows.TakeExportBatch(afterId, currentBatchSize))
                : input.UnhandledErrorOnly == true
                ? await _auditLogRepository.GetUnhandledErrorListByKeysetAsync(
                    input, currentBatchSize, afterId, _handledColumnQueries)
                : await _auditLogRepository.GetListByInputAsync(
                    input, currentBatchSize, skipCount: 0, afterId);

            if (batch.Count == 0)
            {
                break;
            }

            logs.AddRange(batch);
            afterId = batch[^1].Id;

            if (batch.Count < currentBatchSize)
            {
                break;
            }
        }

        var rows = logs.Select(x => new
        {
            执行时间 = x.ExecutionTime,
            用户名 = SpreadsheetTextSanitizer.Sanitize(x.UserName),
            应用 = x.ApplicationName,
            请求方法 = x.HttpMethod,
            地址 = SpreadsheetTextSanitizer.Sanitize(x.Url),
            状态码 = x.HttpStatusCode,
            耗时毫秒 = x.ExecutionDuration,
            客户端IP = SpreadsheetTextSanitizer.Sanitize(x.ClientIpAddress),
            关联ID = SpreadsheetTextSanitizer.Sanitize(x.CorrelationId),
            异常 = SpreadsheetTextSanitizer.Sanitize(x.Exceptions)
        });

        using var stream = new MemoryStream();
        MiniExcel.SaveAs(stream, rows);
        return stream.ToArray();
    }
}
