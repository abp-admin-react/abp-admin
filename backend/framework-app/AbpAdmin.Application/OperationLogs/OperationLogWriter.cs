using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.Guids;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace AbpAdmin.OperationLogs;

public class OperationLogEntry
{
    public string Type { get; init; } = default!;

    public string SubType { get; init; } = default!;

    public string? BizId { get; init; }

    public string? Action { get; init; }

    public string? Extra { get; init; }

    public bool Success { get; init; }

    public string? ErrorMessage { get; init; }

    public string? RequestMethod { get; init; }

    public string? RequestUrl { get; init; }

    public string? ClientIpAddress { get; init; }

    public string? UserAgent { get; init; }

    public string? CorrelationId { get; init; }

    public int Duration { get; init; }
}

public interface IOperationLogWriter
{
    Task WriteAsync(OperationLogEntry entry, CancellationToken cancellationToken = default);
}

public class OperationLogWriter : IOperationLogWriter, ITransientDependency
{
    private readonly IRepository<OperationLog, Guid> _repository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ICancellationTokenProvider _cancellationTokenProvider;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentTenant _currentTenant;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;
    private readonly ILogger<OperationLogWriter> _logger;

    public OperationLogWriter(
        IRepository<OperationLog, Guid> repository,
        IUnitOfWorkManager unitOfWorkManager,
        ICancellationTokenProvider cancellationTokenProvider,
        ICurrentUser currentUser,
        ICurrentTenant currentTenant,
        IGuidGenerator guidGenerator,
        IClock clock,
        ILogger<OperationLogWriter> logger)
    {
        _repository = repository;
        _unitOfWorkManager = unitOfWorkManager;
        _cancellationTokenProvider = cancellationTokenProvider;
        _currentUser = currentUser;
        _currentTenant = currentTenant;
        _guidGenerator = guidGenerator;
        _clock = clock;
        _logger = logger;
    }

    public virtual async Task WriteAsync(OperationLogEntry entry, CancellationToken cancellationToken = default)
    {
        try
        {
            using var cancellation = _cancellationTokenProvider.Use(cancellationToken);
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
            await _repository.InsertAsync(
                new OperationLog(
                    _guidGenerator.Create(),
                    RequiredOrUnknown(entry.Type, OperationLogConsts.MaxTypeLength),
                    RequiredOrUnknown(entry.SubType, OperationLogConsts.MaxSubTypeLength),
                    _currentUser.Id,
                    _currentUser.UserName,
                    _currentTenant.Id,
                    Normalize(entry.BizId, OperationLogConsts.MaxBizIdLength),
                    Normalize(entry.Action, OperationLogConsts.MaxActionLength),
                    Normalize(entry.Extra, OperationLogConsts.MaxExtraLength),
                    entry.Success,
                    Normalize(entry.ErrorMessage, OperationLogConsts.MaxErrorMessageLength),
                    Normalize(entry.RequestMethod, OperationLogConsts.MaxRequestMethodLength),
                    Normalize(entry.RequestUrl, OperationLogConsts.MaxRequestUrlLength),
                    Normalize(entry.ClientIpAddress, OperationLogConsts.MaxClientIpAddressLength),
                    Normalize(entry.UserAgent, OperationLogConsts.MaxUserAgentLength),
                    Normalize(entry.CorrelationId, OperationLogConsts.MaxCorrelationIdLength),
                    entry.Duration,
                    _clock.Now),
                autoSave: true,
                cancellationToken: cancellationToken);
            await uow.CompleteAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "操作日志落库失败：{Type}-{SubType}", entry.Type, entry.SubType);
        }
    }

    private static string? Normalize(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        value = value.Replace("\r\n", "\n");
        var normalized = new char[value.Length];
        var length = 0;
        foreach (var ch in value)
        {
            if (length >= maxLength - 1)
            {
                normalized[length++] = '…';
                break;
            }

            normalized[length++] = char.IsControl(ch) ? ' ' : ch;
        }

        return new string(normalized, 0, length);
    }

    private static string RequiredOrUnknown(string? value, int maxLength)
    {
        var normalized = Normalize(value, maxLength);
        return string.IsNullOrWhiteSpace(normalized) ? "unknown" : normalized;
    }
}
