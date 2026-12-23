using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Contracts;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Ordering.Stubs;

public class StubCollectionIntegrationService : ICollectionIntegrationService, ITransientDependency
{
    private int _seq;

    public int CreateCallCount { get; private set; }

    public int DebitCallCount { get; private set; }

    public int CancelCallCount { get; private set; }

    private readonly object _gate = new();

    public System.Collections.Generic.Dictionary<Guid, CollectionStatus> CancelOutcomes { get; } = new();

    public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<CollectionDto>> BusinessCollections { get; } = new();

    public System.Exception? DebitException { get; set; }

    public System.Exception? CreateException { get; set; }

    public Func<CollectionDto, Task>? OnChannelCreate { get; set; }

    public async Task<CollectionDto> CreateAsync(CreateCollectionInput input, Func<CollectionDto, Task>? onPrepared = null)
    {
        lock (_gate) { CreateCallCount++; }
        if (CreateException != null)
        {
            throw CreateException;
        }

        var dto = new CollectionDto
        {
            Id = Guid.NewGuid(),
            CollectionNo = "STUB" + Interlocked.Increment(ref _seq),
            BusinessType = input.BusinessType,
            BusinessId = input.BusinessId,
            UserId = input.UserId,
            Channel = input.Channel,
            Currency = input.Currency,
            Amount = CollectionAmounts.Format(CollectionAmounts.Parse(input.Amount)),
            Status = CollectionStatus.Pending,
            ExpiresAt = input.ExpiresAt,
            ChannelPayload = "stub://" + input.Channel,
        };

        if (onPrepared != null)
        {
            await onPrepared(dto);
        }

        Track(dto);
        if (OnChannelCreate != null)
        {
            await OnChannelCreate(dto);
        }

        return dto;
    }

    public Task<CancelCollectionResult> CancelAsync(Guid collectionId)
    {
        lock (_gate) { CancelCallCount++; }
        var status = CancelOutcomes.TryGetValue(collectionId, out var s) ? s : CollectionStatus.Closed;
        var dto = Find(collectionId);
        if (dto != null)
        {
            dto.Status = status;
            dto.ChannelResultUnknown = status == CollectionStatus.Pending;
        }

        return Task.FromResult(new CancelCollectionResult
        {
            Collection = dto ?? new CollectionDto
            {
                Id = collectionId,
                CollectionNo = "STUB-CANCELLED",
                Status = status,
                Amount = "0",
                Channel = CollectionChannel.WechatNative,
                Currency = CollectionCurrency.Cny,
            },
        });
    }

    public Task<CollectionDto?> GetAsync(Guid collectionId)
    {
        return Task.FromResult(Find(collectionId));
    }

    public Task<System.Collections.Generic.List<CollectionDto>> ListByBusinessAsync(string businessType, Guid businessId)
    {
        return Task.FromResult(BusinessCollections.TryGetValue(Key(businessType, businessId), out var list)
            ? list
            : []);
    }

    public Task<DebitBalanceResult> DebitBalanceAsync(DebitBalanceInput input)
    {
        lock (_gate) { DebitCallCount++; }
        if (DebitException != null)
        {
            throw DebitException;
        }

        return Task.FromResult(new DebitBalanceResult { BalanceTxnId = Guid.NewGuid() });
    }

    public System.Collections.Generic.Dictionary<string, DebitDto> Debits { get; } = new();

    public System.Collections.Generic.List<Guid> ReversedBusinessIds { get; } = new();

    public void SetDebit(string businessType, Guid businessId, DebitDto dto)
        => Debits[Key(businessType, businessId)] = dto;

    public System.Collections.Generic.List<CreditedTxnDto> CreditedTxns { get; } = new();

    public Task ReverseDebitAsync(string businessType, Guid businessId)
    {
        lock (_gate) { ReversedBusinessIds.Add(businessId); }
        Debits.Remove(Key(businessType, businessId));
        return Task.CompletedTask;
    }

    public Task<DebitDto?> GetDebitAsync(string businessType, Guid businessId)
        => Task.FromResult(Debits.TryGetValue(Key(businessType, businessId), out var dto) ? dto : null);

    public Task<ListCreditedTxnsResult> ListCreditedTxnsAsync(long afterSeq, int maxCount, long rescanBeforeSeq = 0, DateTime? rescanStartedAt = null)
    {
        var through = rescanStartedAt ?? DateTime.Now;
        var cutoff = through.AddDays(-7);
        var forward = CreditedTxns.Where(t => t.Seq > afterSeq).OrderBy(t => t.Seq).Take(maxCount).ToList();
        var rescan = CreditedTxns
            .Where(t => t.Seq <= afterSeq && (rescanBeforeSeq == 0 || t.Seq < rescanBeforeSeq) && t.CreditedAt >= cutoff && t.CreditedAt <= through)
            .OrderByDescending(t => t.Seq).Take(maxCount).ToList();
        var items = forward.Concat(rescan).DistinctBy(t => t.Seq).OrderBy(t => t.Seq).ToList();
        return Task.FromResult(new ListCreditedTxnsResult
        {
            Items = items,
            RescanBeforeSeq = rescan.Count > 0 && rescan.Count == maxCount ? rescan[^1].Seq : 0,
            Cursor = items.Count > 0 ? Math.Max(afterSeq, items.Max(t => t.Seq)) : afterSeq,
        });
    }

    public Task<DepositAddressDto> GetDepositAddressAsync(Guid userId)
        => throw new BusinessException(CollectionErrorCodes.DepositNotOpen);

    public Task<WalletRefundHoldResult> HoldWalletRefundAsync(Guid originalDebitTxnId, string requestId, decimal amount)
        => Task.FromResult(new WalletRefundHoldResult { Applied = false });

    public Task ConfirmWalletRefundHoldAsync(Guid originalDebitTxnId, string requestId)
        => Task.CompletedTask;

    public Task<WalletRefundHoldResult> RefundWalletAsync(Guid originalDebitTxnId, string requestId, decimal amount)
        => Task.FromResult(new WalletRefundHoldResult { Applied = false });

    public Task LinkWalletRefundNoteAsync(Guid originalDebitTxnId, string requestId, decimal? amount = null)
        => Task.CompletedTask;

    public Task<bool> HasWalletRefundAsync(Guid balanceTxnId)
        => Task.FromResult(false);

    public void Track(CollectionDto dto)
    {
        var key = Key(dto.BusinessType, dto.BusinessId);
        if (!BusinessCollections.TryGetValue(key, out var list))
        {
            list = [];
            BusinessCollections[key] = list;
        }

        list.RemoveAll(x => x.Id == dto.Id);
        list.Add(dto);
    }

    private CollectionDto? Find(Guid collectionId)
    {
        foreach (var list in BusinessCollections.Values)
        {
            var hit = list.FirstOrDefault(x => x.Id == collectionId);
            if (hit != null)
            {
                return hit;
            }
        }

        return null;
    }

    private static string Key(string businessType, Guid businessId) => businessType + ":" + businessId.ToString("N");
}
