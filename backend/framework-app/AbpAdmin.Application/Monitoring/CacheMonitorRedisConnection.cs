using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using StackExchange.Redis;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Monitoring;

public class CacheMonitorRedisConnection : ISingletonDependency, IDisposable
{
    private readonly IConfiguration _configuration;

    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private volatile ConnectionMultiplexer? _multiplexer;
    private bool _connectAttempted;
    private bool _disposed;
    private DateTime _lastConnectFailureUtc;

    private static readonly TimeSpan ConnectRetryCooldown = TimeSpan.FromSeconds(30);

    public CacheMonitorRedisConnection(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public string? LastConnectError { get; private set; }

    public virtual bool IsEnabled
    {
        get
        {
            var enabledRaw = _configuration["Redis:IsEnabled"];
            if (!string.IsNullOrEmpty(enabledRaw) &&
                (!bool.TryParse(enabledRaw, out var enabled) || !enabled))
            {
                return false;
            }

            return !string.IsNullOrWhiteSpace(_configuration["Redis:Configuration"]);
        }
    }

    public virtual async Task<ConnectionMultiplexer?> GetMultiplexerAsync()
    {
        if (!IsEnabled)
        {
            return null;
        }

        if (_multiplexer != null)
        {
            return _multiplexer;
        }

        await _connectLock.WaitAsync();
        try
        {
            if (_multiplexer != null)
            {
                return _multiplexer;
            }

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(CacheMonitorRedisConnection));
            }

            if (_connectAttempted &&
                DateTime.UtcNow - _lastConnectFailureUtc < ConnectRetryCooldown)
            {
                return null;
            }

            _connectAttempted = true;
            try
            {
                var options = ConfigurationOptions.Parse(_configuration["Redis:Configuration"]!);
                options.AbortOnConnectFail = true;
                _multiplexer = await ConnectionMultiplexer.ConnectAsync(options);
                LastConnectError = null;
            }
            catch (Exception ex)
            {
                _lastConnectFailureUtc = DateTime.UtcNow;
                LastConnectError = ex.Message;
                throw;
            }

            return _multiplexer;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public void Dispose()
    {
        _connectLock.Wait();
        try
        {
            _disposed = true;
            _multiplexer?.Dispose();
            _multiplexer = null;
        }
        finally
        {
            _connectLock.Release();
        }
    }
}
