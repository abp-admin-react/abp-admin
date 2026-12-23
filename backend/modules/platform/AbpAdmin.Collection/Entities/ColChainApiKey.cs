using System;
using Volo.Abp.Domain.Entities;

namespace AbpAdmin.Collection.Entities;

public enum ChainApiKeyProvider
{
    RpcBsc = 1,

    EtherscanV2 = 2,
}

public class ColChainApiKey : BasicAggregateRoot<Guid>
{
    public ColChainApiKey(Guid id)
        : base(id)
    {
    }

    protected ColChainApiKey()
    {
    }

    public Guid NetworkId { get; set; }

    public ChainApiKeyProvider Provider { get; set; }

    public string? Label { get; set; }

    public string KeyHash { get; set; } = default!;

    public string KeyCipher { get; set; } = default!;

    public bool IsEnabled { get; set; }

    public DateTime? LastUsedAt { get; set; }

    public int ConsecutiveFailures { get; set; }

    public DateTime CreationTime { get; set; }
}
