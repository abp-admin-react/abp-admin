using Volo.Abp;
using Volo.Abp.ExceptionHandling;

namespace AbpAdmin.RateLimiting;

public class AbpAdminOperationRateLimitingException : BusinessException, IHasHttpStatusCode
{
    public int HttpStatusCode => 429;

    public AbpAdminOperationRateLimitingException(string code)
        : base(code)
    {
    }
}
