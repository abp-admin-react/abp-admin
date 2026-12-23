using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.OperationLogs;

namespace AbpAdmin.Settings;

public class RecordingOperationLogWriter : IOperationLogWriter
{
    public List<OperationLogEntry> Entries { get; } = [];

    public Task WriteAsync(OperationLogEntry entry, CancellationToken cancellationToken = default)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }
}
