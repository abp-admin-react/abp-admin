using System;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Ledger.Entities;

/// <summary>同一业务类型和阶段可有多版规则。覆盖原版本会使历史凭证无法还原当时的过账依据。</summary>
public class FinPostingRule : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }

    public string BizType { get; set; } = default!;

    public string Phase { get; set; } = default!;

    public int Version { get; set; } = 1;

    public FinPostingRuleStatus Status { get; set; } = FinPostingRuleStatus.Approved;

    public string TemplateJson { get; set; } = "[]";

    public string? Description { get; set; }

    protected FinPostingRule() { }

    public FinPostingRule(
        Guid id,
        string bizType,
        string phase,
        string templateJson,
        int version = 1,
        string? description = null,
        Guid? tenantId = null)
        : base(id)
    {
        BizType = bizType;
        Phase = phase;
        TemplateJson = templateJson;
        Version = version;
        Description = description;
        TenantId = tenantId;
    }
}
