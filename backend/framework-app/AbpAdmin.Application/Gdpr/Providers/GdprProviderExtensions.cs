namespace AbpAdmin.Gdpr.Providers;

internal static class GdprProviderExtensions
{
    internal static GdprUserDataPreparedEto Prepared(this GdprUserDataRequestedEto request, string provider, string data) =>
        new()
        {
            TenantId = request.TenantId,
            RequestId = request.RequestId,
            UserId = request.UserId,
            Provider = provider,
            Data = data
        };
}
