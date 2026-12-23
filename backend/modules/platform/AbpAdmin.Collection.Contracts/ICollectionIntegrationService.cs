using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;

namespace AbpAdmin.Collection.Contracts;

[IntegrationService]
public interface ICollectionIntegrationService
{
    Task<CollectionDto> CreateAsync(CreateCollectionInput input, Func<CollectionDto, Task>? onPrepared = null);

    Task<CancelCollectionResult> CancelAsync(Guid collectionId);

    Task<CollectionDto?> GetAsync(Guid collectionId);

    Task<List<CollectionDto>> ListByBusinessAsync(string businessType, Guid businessId);

    Task<DebitBalanceResult> DebitBalanceAsync(DebitBalanceInput input);

    Task ReverseDebitAsync(string businessType, Guid businessId);

    Task<DebitDto?> GetDebitAsync(string businessType, Guid businessId);

    Task<ListCreditedTxnsResult> ListCreditedTxnsAsync(long afterSeq, int maxCount, long rescanBeforeSeq = 0, DateTime? rescanStartedAt = null);

    Task<DepositAddressDto> GetDepositAddressAsync(Guid userId);

    Task<WalletRefundHoldResult> HoldWalletRefundAsync(Guid originalDebitTxnId, string requestId, decimal amount);

    Task ConfirmWalletRefundHoldAsync(Guid originalDebitTxnId, string requestId);

    Task<WalletRefundHoldResult> RefundWalletAsync(Guid originalDebitTxnId, string requestId, decimal amount);

    Task LinkWalletRefundNoteAsync(Guid originalDebitTxnId, string requestId, decimal? amount = null);

    /// <summary>该扣款是否已有待核实、已核实或已入账的钱包退款。补状态作业不能再把它当成未处理的支付。</summary>
    Task<bool> HasWalletRefundAsync(Guid balanceTxnId);
}

public class WalletRefundHoldResult
{
    public bool Applied { get; set; }

    public Guid? RefundId { get; set; }

    public string? RequestId { get; set; }
}
