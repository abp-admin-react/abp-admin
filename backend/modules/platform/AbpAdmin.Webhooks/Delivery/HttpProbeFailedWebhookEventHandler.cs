using System.Threading.Tasks;
using AbpAdmin.Monitoring;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;
using Volo.Abp.Uow;

namespace AbpAdmin.Webhooks.Delivery;

public class HttpProbeFailedWebhookEventHandler : ILocalEventHandler<HttpProbeFailedEto>, ITransientDependency
{
    private readonly IWebhookPublisher _webhookPublisher;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public HttpProbeFailedWebhookEventHandler(
        IWebhookPublisher webhookPublisher,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _webhookPublisher = webhookPublisher;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async Task HandleEventAsync(HttpProbeFailedEto eventData)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true);
        await _webhookPublisher.PublishAsync(HttpProbeFailedEto.WebhookEventName, new
        {
            eventData.Url,
            eventData.StatusCode,
            eventData.ErrorMessage,
            eventData.OccurredAt,
        });
        await uow.CompleteAsync();
    }
}
