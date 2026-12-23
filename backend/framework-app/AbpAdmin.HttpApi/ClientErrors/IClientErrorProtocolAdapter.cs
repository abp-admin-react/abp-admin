using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace AbpAdmin.ClientErrors;

public interface IClientErrorProtocolAdapter
{
    ErrorProtocol Protocol { get; }

    Task<bool> TryWriteProtocolErrorAsync(
        HttpContext httpContext,
        ClientErrorHttpProjection projection,
        CancellationToken cancellationToken = default);
}
