using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.OperationLogs;

public class OperationLog : Entity<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual Guid? UserId { get; protected set; }

    public virtual string? UserName { get; protected set; }

    public virtual string Type { get; protected set; } = default!;

    public virtual string SubType { get; protected set; } = default!;

    public virtual string? BizId { get; protected set; }

    public virtual string? Action { get; protected set; }

    public virtual string? Extra { get; protected set; }

    public virtual bool Success { get; protected set; }

    public virtual string? ErrorMessage { get; protected set; }

    public virtual string? RequestMethod { get; protected set; }

    public virtual string? RequestUrl { get; protected set; }

    public virtual string? ClientIpAddress { get; protected set; }

    public virtual string? UserAgent { get; protected set; }

    public virtual string? CorrelationId { get; protected set; }

    public virtual int Duration { get; protected set; }

    public virtual DateTime ExecutionTime { get; protected set; }

    protected OperationLog() { }

    public OperationLog(
        Guid id,
        string type,
        string subType,
        Guid? userId,
        string? userName,
        Guid? tenantId,
        string? bizId,
        string? action,
        string? extra,
        bool success,
        string? errorMessage,
        string? requestMethod,
        string? requestUrl,
        string? clientIpAddress,
        string? userAgent,
        string? correlationId,
        int duration,
        DateTime executionTime)
        : base(id)
    {
        Type = Check.NotNullOrWhiteSpace(type, nameof(type), maxLength: OperationLogConsts.MaxTypeLength);
        SubType = Check.NotNullOrWhiteSpace(subType, nameof(subType), maxLength: OperationLogConsts.MaxSubTypeLength);
        UserId = userId;
        UserName = Check.Length(userName, nameof(userName), OperationLogConsts.MaxUserNameLength);
        TenantId = tenantId;
        BizId = Check.Length(bizId, nameof(bizId), OperationLogConsts.MaxBizIdLength);
        Action = Check.Length(action, nameof(action), OperationLogConsts.MaxActionLength);
        Extra = Check.Length(extra, nameof(extra), OperationLogConsts.MaxExtraLength);
        Success = success;
        ErrorMessage = Check.Length(errorMessage, nameof(errorMessage), OperationLogConsts.MaxErrorMessageLength);
        RequestMethod = Check.Length(requestMethod, nameof(requestMethod), OperationLogConsts.MaxRequestMethodLength);
        RequestUrl = Check.Length(requestUrl, nameof(requestUrl), OperationLogConsts.MaxRequestUrlLength);
        ClientIpAddress = Check.Length(clientIpAddress, nameof(clientIpAddress), OperationLogConsts.MaxClientIpAddressLength);
        UserAgent = Check.Length(userAgent, nameof(userAgent), OperationLogConsts.MaxUserAgentLength);
        CorrelationId = Check.Length(correlationId, nameof(correlationId), OperationLogConsts.MaxCorrelationIdLength);
        Duration = duration;
        ExecutionTime = executionTime;
    }
}
