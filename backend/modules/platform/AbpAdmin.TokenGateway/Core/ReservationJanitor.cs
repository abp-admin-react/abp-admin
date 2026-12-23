using AbpAdmin.TokenGateway.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Threading;

namespace AbpAdmin.TokenGateway.Core;

public class ReservationJanitor : AsyncPeriodicBackgroundWorkerBase
{
    private readonly Wallet _wallet;
    private readonly IDbContextFactory<TokenGatewayDbContext> _dbf;
    private readonly TimeProvider _clock;
    private readonly TokenGatewayOptions _options;
    private readonly ILogger<ReservationJanitor> _log;

    private const int BatchLimit = 200;

    public ReservationJanitor(
        AbpAsyncTimer timer,
        IServiceScopeFactory scopeFactory,
        Wallet wallet,
        IDbContextFactory<TokenGatewayDbContext> dbf,
        TimeProvider clock,
        IOptions<TokenGatewayOptions> options,
        ILogger<ReservationJanitor> log)
        : base(timer, scopeFactory)
    {
        if (options.Value.ReservationStaleHours < 1)
        {
            throw new Volo.Abp.AbpInitializationException(
                "TokenGateway:ReservationStaleHours 必须 ≥ 1（正常对话生命周期以分钟计，无需更激进的阈值）");
        }
        timer.Period = 30 * 60 * 1000;
        _wallet = wallet;
        _dbf = dbf;
        _clock = clock;
        _options = options.Value;
        _log = log;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var cutoff = _clock.GetUtcNow().AddHours(-_options.ReservationStaleHours);
        await using var db = await _dbf.CreateDbContextAsync();
        var stale = await db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Open && r.CreatedAt < cutoff)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new { r.Id, r.UserId, r.Amount })
            .Take(BatchLimit)
            .ToListAsync(workerContext.CancellationToken);

        foreach (var r in stale)
        {
            try
            {
                await _wallet.ReleaseAsync(r.UserId, r.Id);
                _log.LogWarning(
                    "催收滞留预占单：{ReservationId}（用户 {UserId}，{Amount} token，创建早于 {Cutoff:o}）——进程中断残留，已全额解冻",
                    r.Id, r.UserId, r.Amount, cutoff);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "催收滞留预占单失败：{ReservationId}（用户 {UserId}），下轮重试", r.Id, r.UserId);
            }
        }

        if (stale.Count >= BatchLimit)
        {
            _log.LogWarning("滞留预占单单轮达 {Limit} 上限（可能仍有剩余），下轮继续；如持续增长请检查宿主崩溃/上游健康度", BatchLimit);
        }
    }
}
