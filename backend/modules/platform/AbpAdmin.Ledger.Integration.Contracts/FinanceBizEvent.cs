using System;
using System.Collections.Generic;

namespace AbpAdmin.Ledger.Integration.Contracts;

/// <summary>同一阶段允许多批次过账。单次过账须把空批次统一为空字符串，否则重试可能生成另一张凭证。</summary>
public sealed record FinanceBizEvent(
    string BizType,
    string BizRefId,
    string Phase,
    string Currency,
    decimal Amount,
    Guid? UserId = null,
    Guid? AgentId = null,
    AccountRef? From = null,
    AccountRef? To = null,
    IDictionary<string, string>? Dimensions = null,
    string? Summary = null,
    Guid? OperatorId = null,
    string? BatchKey = null)
{
    public const decimal MaxAmount = 9_999_999_999m;
}
