using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Ledger.Entities;

/// <summary>分录只追加，冲销必须另记反向分录。覆盖原分录会破坏历史对账。</summary>
public class FinEntry : Entity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }

    public Guid VoucherId { get; set; }

    public Guid SubAccountId { get; set; }

    public decimal Debit { get; set; }

    public decimal Credit { get; set; }

    public decimal? BalanceAfter { get; set; }

    public string? Dimensions { get; set; }

    public int Seq { get; set; }

    protected FinEntry() { }

    public FinEntry(
        Guid id,
        Guid voucherId,
        Guid subAccountId,
        decimal debit,
        decimal credit,
        int seq,
        string? dimensions = null,
        Guid? tenantId = null)
        : base(id)
    {
        VoucherId = voucherId;
        SubAccountId = subAccountId;
        Debit = debit;
        Credit = credit;
        Seq = seq;
        Dimensions = dimensions;
        TenantId = tenantId;
    }
}
