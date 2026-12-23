using System;
using Volo.Abp.EventBus;

namespace AbpAdmin.Gdpr;

[EventName("AbpAdmin.Gdpr.UserDataPrepared")]
public class GdprUserDataPreparedEto
{
    public Guid? TenantId { get; set; }

    public Guid RequestId { get; set; }

    public Guid UserId { get; set; }

    public string Provider { get; set; } = default!;

    public string Data { get; set; } = default!;
}
