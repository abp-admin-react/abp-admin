using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Ordering.Entities;

public class OrdJobState : Entity<string>
{
    protected OrdJobState()
    {
    }

    public OrdJobState(string jobType)
    {
        Id = jobType;
    }

    public long CreditCursor { get; set; }

    public long CreditRescanBeforeSeq { get; set; }

    public DateTime? CreditRescanStartedAt { get; set; }

    public Guid? PendingCollectionBeforeId { get; set; }
    public Guid? PaidCollectionBeforeId { get; set; }
    public Guid? ClosedCollectionBeforeId { get; set; }
    public Guid? PendingDebitBeforeId { get; set; }
    public Guid? ClosedDebitBeforeId { get; set; }

    public string? SkippedTxnsJson { get; set; }

    public DateTime? CursorLastAdvancedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
