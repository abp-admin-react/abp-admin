using System;
using System.Threading.Tasks;
using AbpAdmin.Collection.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.EventBus.Distributed;

namespace AbpAdmin.Collection.Chain;

/// <summary>未保存运行配置时使用部署收件人。显式空名单表示只写日志，回退到部署名单会向已移除的收件人发信。</summary>
public class ChainAlertService
{
    private readonly Guid[] _recipients;
    private readonly IDistributedEventBus _eventBus;
    private readonly ILogger<ChainAlertService> _logger;
    private readonly IServiceScopeFactory? _scopeFactory;

    public ChainAlertService(Guid[] recipients, IDistributedEventBus eventBus, ILogger<ChainAlertService> logger,
        IServiceScopeFactory? scopeFactory = null)
    {
        _recipients = recipients;
        _eventBus = eventBus;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    public virtual async Task RaiseAsync(string? prefix, string title, string detail)
    {
        if (prefix != null)
        {
            _logger.LogError("{Prefix}{Title}: {Detail}", prefix, title, detail);
        }
        else
        {
            _logger.LogWarning("[Collection] {Title}: {Detail}", title, detail);
        }

        try
        {
            using var scope = _scopeFactory?.CreateScope();
            var runtime = scope == null ? null
                : await scope.ServiceProvider.GetRequiredService<ChainRuntimeSettings>().ReadAsync();
            var recipients = runtime?.AlertRecipientUserIds ?? _recipients;
            if (recipients.Length == 0)
            {
                _logger.LogWarning("链上告警未设置站内信收件人：{Title}", title);
                return;
            }

            await _eventBus.PublishAsync(new AbpAdmin.Notifications.CreateInAppNotificationEto(
                null, recipients, title, body: detail));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "站内信告警发布失败（{Title}）；日志侧告警已落", title);
        }
    }

    public static bool ShouldAlert(DateTime? lastAlertedAt, TimeSpan cooldown, DateTime now)
    {
        return lastAlertedAt == null || now - lastAlertedAt.Value >= cooldown;
    }
}
