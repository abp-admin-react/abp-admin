using System;
using Volo.Abp.EventBus;

namespace AbpAdmin.Gdpr;

[EventName("AbpAdmin.Gdpr.UserDataDeletionRequested")]
public class GdprUserDataDeletionRequestedEto
{
    public Guid? TenantId { get; set; }

    public Guid UserId { get; set; }
}
