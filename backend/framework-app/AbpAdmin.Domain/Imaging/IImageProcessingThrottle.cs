using System;
using System.Threading;
using System.Threading.Tasks;

namespace AbpAdmin.Imaging;

public interface IImageProcessingThrottle
{
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);
}
