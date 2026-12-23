using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;

namespace AbpAdmin.Imaging;

public static class LimitedStreamExtensions
{
    public static async Task LimitedCopyToAsync(
        this Stream source,
        Stream destination,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (total + read > maxBytes)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Imaging.AvatarTooLarge)
                    .WithData("MaxSize", maxBytes);
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            total += read;
        }
    }
}
