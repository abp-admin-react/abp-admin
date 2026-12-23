using System;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Ledger.Entities;

/// <summary>同一租户、业务类型、单据、阶段和批次只能有一张凭证。单次过账统一使用空批次，避免重试生成新凭证。</summary>
public class FinVoucher : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }

    public string BizType { get; set; } = default!;

    public string BizRefId { get; set; } = default!;

    public string Phase { get; set; } = default!;

    public string BatchKey { get; set; } = "";

    public int RuleVersion { get; set; }

    public Guid? PeriodId { get; set; }

    public FinVoucherStatus Status { get; set; } = FinVoucherStatus.Posted;

    public Guid? ReversalOf { get; set; }

    public Guid? AgentId { get; set; }

    public bool IsDemo { get; set; }

    public DateTime PostedTime { get; set; }

    public string? Summary { get; set; }

    public string Currency { get; set; } = default!;

    public decimal Amount { get; set; }

    public Guid? UserId { get; set; }

    public string Fingerprint { get; set; } = "";

    protected FinVoucher() { }

    public FinVoucher(
        Guid id,
        string bizType,
        string bizRefId,
        string phase,
        string currency,
        decimal amount,
        string? batchKey = null,
        int ruleVersion = 1,
        Guid? agentId = null,
        bool isDemo = false,
        string? summary = null,
        Guid? tenantId = null)
        : base(id)
    {
        BizType = bizType;
        BizRefId = bizRefId;
        Phase = phase;
        BatchKey = batchKey ?? "";
        Currency = currency;
        Amount = amount;
        RuleVersion = ruleVersion;
        AgentId = agentId;
        IsDemo = isDemo;
        Summary = summary;
        TenantId = tenantId;
    }
}
