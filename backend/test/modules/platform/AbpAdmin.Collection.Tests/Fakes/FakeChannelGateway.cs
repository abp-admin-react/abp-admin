using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Collection.Channels;
using AbpAdmin.Collection.Contracts;

namespace AbpAdmin.Collection.Fakes;

public class FakeChannelGateway : ICollectionChannelGateway
{
    public static FakeChannelGateway Wechat { get; } = new(CollectionChannel.WechatNative);

    public static FakeChannelGateway Alipay { get; } = new(CollectionChannel.AlipayPrecreate);

    public ConcurrentDictionary<string, ChannelCreateResult> CreateResults { get; } = new();

    public ConcurrentDictionary<string, ChannelCloseResult> CloseResults { get; } = new();

    public ConcurrentDictionary<string, ChannelQueryResult> QueryResults { get; } = new();

    public ChannelCreateResult? NextCreateResult { get; set; }

    public Func<ChannelCreateRequest, Task<ChannelCreateResult>>? OnCreate { get; set; }

    public Func<ChannelCloseRequest, Task<ChannelCloseResult>>? OnClose { get; set; }

    private int _createCallCount;
    private int _closeCallCount;
    public int CreateCallCount => _createCallCount;
    public int CloseCallCount => _closeCallCount;

    private readonly CollectionChannel _channel;

    private FakeChannelGateway(CollectionChannel channel)
    {
        _channel = channel;
    }

    public CollectionChannel Channel => _channel;

    public string MerchantAccountId => "test-" + _channel;

    public Task<ChannelCreateResult> CreateAsync(ChannelCreateRequest request, CancellationToken cancellationToken = default)
    {
        var count = Interlocked.Increment(ref _createCallCount);
        if (OnCreate is { } onCreate)
        {
            return onCreate(request);
        }

        if (NextCreateResult != null)
        {
            var oneShot = NextCreateResult;
            NextCreateResult = null;
            return Task.FromResult(oneShot);
        }

        return Task.FromResult(CreateResults.TryGetValue(request.CollectionNo, out var result)
            ? result
            : new ChannelCreateResult(Succeeded: true, TradeNo: "fake-trade-" + _channel + count, Payload: "fake://" + _channel));
    }

    public Task<ChannelQueryResult> QueryAsync(ChannelQueryRequest request, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(QueryResults.TryGetValue(request.CollectionNo, out var result)
            ? result
            : new ChannelQueryResult(ChannelQueryOutcome.Pending));
    }

    public Task<ChannelCloseResult> CloseAsync(ChannelCloseRequest request, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _closeCallCount);
        if (OnClose is { } onClose)
        {
            return onClose(request);
        }

        return Task.FromResult(CloseResults.TryGetValue(request.CollectionNo, out var result)
            ? result
            : new ChannelCloseResult(ChannelCloseOutcome.Closed));
    }

    public void Reset()
    {
        CreateResults.Clear();
        CloseResults.Clear();
        QueryResults.Clear();
        NextCreateResult = null;
        OnCreate = null;
        OnClose = null;
        _createCallCount = 0;
        _closeCallCount = 0;
    }
}
