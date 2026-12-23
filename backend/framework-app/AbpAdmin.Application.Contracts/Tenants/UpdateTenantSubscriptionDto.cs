using System;
using System.ComponentModel.DataAnnotations;

namespace AbpAdmin.Tenants;

/// <summary>仅提交有权修改且实际发生变化的字段。指定修改时，空值表示解除版本或取消期限。</summary>
public sealed class UpdateTenantSubscriptionDto
{
    [Required]
    public string ConcurrencyStamp { get; set; } = default!;
    public bool ChangeEdition { get; set; }
    public Guid? EditionId { get; set; }
    public bool ChangeExpiry { get; set; }
    public DateTimeOffset? EditionEndDateUtc { get; set; }
}
