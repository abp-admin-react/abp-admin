using Volo.Abp;
using Volo.Abp.ExceptionHandling;

namespace AbpAdmin.Imaging;

public class AbpAdminImageProcessingBusyException : BusinessException, IHasHttpStatusCode
{
    public int HttpStatusCode => 503;

    public int RetryAfterSeconds { get; }

    public AbpAdminImageProcessingBusyException(int retryAfterSeconds)
        : base(AbpAdminDomainErrorCodes.Imaging.ImageProcessingBusy)
    {
        RetryAfterSeconds = retryAfterSeconds;
        this.WithData(nameof(RetryAfterSeconds), retryAfterSeconds);
    }
}
