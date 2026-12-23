using System;
using AbpAdmin.Ledger.Integration.Contracts;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Ledger.Entities;

/// <summary>当前仅维护开放期间。新增关账流程时须同步检查过账日期，避免将凭证写入已关闭期间。</summary>
public class FinPeriod : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public FinPeriodStatus Status { get; set; } = FinPeriodStatus.Open;

    protected FinPeriod() { }

    public FinPeriod(Guid id, int year, int month, Guid? tenantId = null)
        : base(id)
    {
        Year = year;
        Month = month;
        TenantId = tenantId;
    }
}
