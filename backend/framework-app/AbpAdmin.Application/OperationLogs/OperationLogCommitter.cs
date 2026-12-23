using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace AbpAdmin.OperationLogs;

public class OperationLogCommitter : ITransientDependency
{
    private readonly IOperationLogWriter _writer;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ILogger<OperationLogCommitter> _logger;

    public OperationLogCommitter(
        IOperationLogWriter writer,
        IUnitOfWorkManager unitOfWorkManager,
        ILogger<OperationLogCommitter> logger)
    {
        _writer = writer;
        _unitOfWorkManager = unitOfWorkManager;
        _logger = logger;
    }

    public Task WriteAsync(OperationLogEntry entry)
    {
        if (entry.Success && _unitOfWorkManager.Current is { } uow)
        {
            uow.OnCompleted(() => WriteSafelyAsync(entry));
            return Task.CompletedTask;
        }

        return WriteSafelyAsync(entry);
    }

    private async Task WriteSafelyAsync(OperationLogEntry entry)
    {
        try
        {
            await _writer.WriteAsync(entry);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "操作日志写入失败（Type={Type}, SubType={SubType}）",
                entry.Type, entry.SubType);
        }
    }
}
