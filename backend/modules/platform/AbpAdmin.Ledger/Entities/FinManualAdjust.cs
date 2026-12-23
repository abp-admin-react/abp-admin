using System;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Ledger.Entities;

/// <summary>实体只校验状态转换。提交原因和自审权限由应用服务校验，直接调用实体方法会绕过这些约束。</summary>
public class FinManualAdjust : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }

    public Guid ApplicantId { get; private set; }

    public Guid? AuditorId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = default!;

    public Guid DebitAccountId { get; private set; }

    public FinOwnerType DebitOwnerType { get; private set; }

    public string DebitOwnerId { get; private set; } = "";

    public Guid CreditAccountId { get; private set; }

    public FinOwnerType CreditOwnerType { get; private set; }

    public string CreditOwnerId { get; private set; } = "";

    public string? Reason { get; private set; }

    public string? RejectReason { get; private set; }

    public FinManualAdjustStatus Status { get; private set; } = FinManualAdjustStatus.Draft;

    public DateTime? SubmittedAt { get; private set; }

    public DateTime? AuditedAt { get; private set; }

    public Guid? VoucherId { get; private set; }

    public Guid? ReversalVoucherId { get; private set; }

    protected FinManualAdjust() { }

    public FinManualAdjust(Guid id, Guid applicantId, FinManualAdjustLines lines, string? reason, Guid? tenantId)
        : base(id)
    {
        ApplicantId = applicantId;
        TenantId = tenantId;
        Apply(lines, reason);
    }

    public void Update(FinManualAdjustLines lines, string? reason)
    {
        Require(FinManualAdjustStatus.Draft);
        Apply(lines, reason);
    }

    public void Submit(DateTime now)
    {
        Require(FinManualAdjustStatus.Draft);
        Status = FinManualAdjustStatus.Pending;
        SubmittedAt = now;
    }

    /// <summary>实体允许空驳回原因。应用服务必须检查必填项，否则申请人无法获知驳回原因。</summary>
    public void Reject(Guid auditorId, string? reason, DateTime now)
    {
        Require(FinManualAdjustStatus.Pending);
        AuditorId = auditorId;
        AuditedAt = now;
        RejectReason = reason;
        Status = FinManualAdjustStatus.Rejected;
    }

    /// <summary>重新提交后仍需展示上次的驳回原因。重开时清空审核人和时间，不能一并清空 RejectReason。</summary>
    public void Reopen()
    {
        Require(FinManualAdjustStatus.Rejected);
        Status = FinManualAdjustStatus.Draft;
        AuditorId = null;
        AuditedAt = null;
        SubmittedAt = null;
    }

    /// <summary>入账状态必须与同一事务生成的调账凭证关联，分开提交会留下无凭证的已入账单据。</summary>
    public void MarkPosted(Guid auditorId, Guid voucherId, DateTime now)
    {
        Require(FinManualAdjustStatus.Pending);
        AuditorId = auditorId;
        AuditedAt = now;
        VoucherId = voucherId;
        Status = FinManualAdjustStatus.Posted;
    }

    /// <summary>红冲凭证单独记录。覆盖原 VoucherId 会导致审计时无法追溯初始分录。</summary>
    public void MarkReversed(Guid reversalVoucherId)
    {
        Require(FinManualAdjustStatus.Posted);
        ReversalVoucherId = reversalVoucherId;
        Status = FinManualAdjustStatus.Reversed;
    }

    public void EnsureDeletable() => Require(FinManualAdjustStatus.Draft);

    public void Require(FinManualAdjustStatus expected)
    {
        if (Status != expected)
        {
            throw new BusinessException(FinanceErrorCodes.AdjustInvalidStatus)
                .WithData("Status", Status.ToString())
                .WithData("Expected", expected.ToString());
        }
    }

    private void Apply(FinManualAdjustLines lines, string? reason)
    {
        Amount = lines.Amount;
        Currency = lines.Currency;
        DebitAccountId = lines.DebitAccountId;
        DebitOwnerType = lines.DebitOwnerType;
        DebitOwnerId = lines.DebitOwnerId ?? "";
        CreditAccountId = lines.CreditAccountId;
        CreditOwnerType = lines.CreditOwnerType;
        CreditOwnerId = lines.CreditOwnerId ?? "";
        Reason = reason;
    }
}

public sealed record FinManualAdjustLines(
    decimal Amount,
    string Currency,
    Guid DebitAccountId,
    FinOwnerType DebitOwnerType,
    string? DebitOwnerId,
    Guid CreditAccountId,
    FinOwnerType CreditOwnerType,
    string? CreditOwnerId);
