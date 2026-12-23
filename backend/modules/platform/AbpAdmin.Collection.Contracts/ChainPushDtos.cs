using System;
using System.Threading.Tasks;

namespace AbpAdmin.Collection.Contracts;

[Serializable]
public class ChainScanProgressEto
{
    public string Symbol { get; set; } = default!;
    public long? LastScannedBlock { get; set; }
    public long? LatestChainHead { get; set; }
    public long? BlocksBehind { get; set; }
    public DateTime? LastScanAt { get; set; }
    public bool IsEnabled { get; set; }
}

[Serializable]
public class ChainDepositChangedEto
{
    public Guid DepositOrderId { get; set; }
    public string TxHash { get; set; } = default!;
    public string Symbol { get; set; } = default!;
    public Guid UserId { get; set; }
    public string Status { get; set; } = default!;
    public string? Amount { get; set; }
    public long BlockNumber { get; set; }
    public DateTime CreationTime { get; set; }
}

[Serializable]
public class ChainSweepChangedEto
{
    public Guid SweepTaskId { get; set; }
    public string Symbol { get; set; } = default!;
    public Guid UserId { get; set; }
    public string Status { get; set; } = default!;
    public string Amount { get; set; } = default!;
    public DateTime StatusChangedAt { get; set; }
}

[Serializable]
public class ChainVaultCheckEto
{
    public string ReconciliationStatus { get; set; } = "Legacy";
    public long? ReferenceBlock { get; set; }
    public string? ReferenceVaultAddress { get; set; }
    public string? PendingCredit { get; set; }
    public string? PostedAfterBlock { get; set; }
    public string? ReconciledDifference { get; set; }
    public Guid CheckId { get; set; }
    public string Symbol { get; set; } = default!;
    public string VaultBalance { get; set; } = default!;
    public string UserTotal { get; set; } = default!;
    public string Difference { get; set; } = default!;
    public DateTime CheckedAt { get; set; }
}

[Serializable]
public class ChainHotWalletChangedEto
{
    public Guid TxnId { get; set; }
    public string Symbol { get; set; } = default!;
    public string Status { get; set; } = default!;
    public string Direction { get; set; } = default!;
    public string TxHash { get; set; } = default!;
    public string Amount { get; set; } = default!;
    public string To { get; set; } = default!;
    public long BlockNumber { get; set; }
}

public interface IChainPushNotifier
{
    Task PushScanProgressAsync(ChainScanProgressEto progress);
    Task PushDepositChangedAsync(ChainDepositChangedEto deposit);
    Task PushSweepChangedAsync(ChainSweepChangedEto sweep);
    Task PushVaultCheckAsync(ChainVaultCheckEto check);
    Task PushHotWalletChangedAsync(ChainHotWalletChangedEto txn);
}
