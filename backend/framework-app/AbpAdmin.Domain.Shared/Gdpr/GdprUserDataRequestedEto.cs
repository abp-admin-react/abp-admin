using System;
using Volo.Abp.EventBus;

namespace AbpAdmin.Gdpr;

[EventName("AbpAdmin.Gdpr.UserDataRequested")]
public class GdprUserDataRequestedEto
{
    public Guid? TenantId { get; set; }

    public Guid RequestId { get; set; }

    public Guid UserId { get; set; }
}
