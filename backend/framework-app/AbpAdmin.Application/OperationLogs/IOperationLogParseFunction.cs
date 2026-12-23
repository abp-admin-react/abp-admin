using System.Threading.Tasks;

namespace AbpAdmin.OperationLogs;

public interface IOperationLogParseFunction
{
    string Name { get; }

    ValueTask<string?> ResolveAsync(object? value);
}
