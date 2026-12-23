using System;

namespace AbpAdmin.Monitoring;

public class HttpProbeFailedEto
{
    public const string WebhookEventName = "AbpAdmin.HttpProbe.Failed";

    public string Url { get; set; } = default!;

    public int? StatusCode { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime OccurredAt { get; set; }
}
