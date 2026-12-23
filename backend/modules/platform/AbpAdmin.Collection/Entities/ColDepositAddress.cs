using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public class ColDepositAddress : BasicAggregateRoot<Guid>
{
    public ColDepositAddress(Guid id)
        : base(id)
    {
    }

    protected ColDepositAddress()
    {
    }

    public Guid UserId { get; set; }

    public Guid NetworkId { get; set; }

    public string Address { get; set; } = default!;

    public int AddressIndex { get; set; }

    public bool IsRetired { get; set; }

    public DateTime CreationTime { get; set; }
}
