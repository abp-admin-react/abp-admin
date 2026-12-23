using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Webhooks;

public interface IWebhookSubscriptionAppService : IApplicationService
{
    Task<PagedResultDto<WebhookSubscriptionDto>> QueryAsync(GridQueryInput input);

    Task<PagedResultDto<WebhookSubscriptionDto>> GetListAsync(GetWebhookSubscriptionListInput input);

    Task<WebhookSubscriptionDto> GetAsync(Guid id);

    Task<WebhookSubscriptionDto> CreateAsync(CreateWebhookSubscriptionInput input);

    Task<WebhookSubscriptionDto> UpdateAsync(Guid id, UpdateWebhookSubscriptionInput input);

    Task DeleteAsync(Guid id);
}

public class WebhookSubscriptionDto : AuditedEntityDto<Guid>
{
    public string WebhookUri { get; set; } = default!;

    public bool HasSecret { get; set; }

    public string? Description { get; set; }

    public bool IsActive { get; set; }

    public List<string> Events { get; set; } = new();
}

public class GetWebhookSubscriptionListInput : PagedResultRequestDto
{
    public string? Filter { get; set; }

    public bool? IsActive { get; set; }
}

public class CreateWebhookSubscriptionInput
{
    [Required]
    [StringLength(512)]
    public string WebhookUri { get; set; } = default!;

    [Required]
    [StringLength(256)]
    public string Secret { get; set; } = default!;

    [StringLength(256)]
    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;

    [Required]
    [MinLength(1)]
    public List<string> Events { get; set; } = new();
}

public class UpdateWebhookSubscriptionInput
{
    [Required]
    [StringLength(512)]
    public string WebhookUri { get; set; } = default!;

    [StringLength(256)]
    public string? Secret { get; set; }

    [StringLength(256)]
    public string? Description { get; set; }

    public bool IsActive { get; set; }

    [Required]
    [MinLength(1)]
    public List<string> Events { get; set; } = new();
}

public interface IWebhookSendRecordAppService : IApplicationService
{
    Task<PagedResultDto<WebhookSendRecordDto>> QueryAsync(GridQueryInput input);

    Task<PagedResultDto<WebhookSendRecordDto>> GetListAsync(GetWebhookSendRecordListInput input);

    Task DeleteAsync(Guid id);

    Task ResendAsync(Guid id);
}

public class WebhookSendRecordDto : AuditedEntityDto<Guid>
{
    public Guid SubscriptionId { get; set; }

    public string EventName { get; set; } = default!;

    public string Payload { get; set; } = default!;

    public bool Succeeded { get; set; }

    public int? ResponseStatusCode { get; set; }

    public string? ResponseBody { get; set; }

    public int AttemptCount { get; set; }

    public DateTime LastAttemptTime { get; set; }
}

public class GetWebhookSendRecordListInput : PagedResultRequestDto
{
    public Guid? SubscriptionId { get; set; }

    public string? EventName { get; set; }

    public bool? Succeeded { get; set; }
}
