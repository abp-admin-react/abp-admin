using System;
using System.Threading.Tasks;
using AbpAdmin.Ledger.Integration.Contracts;
using AbpAdmin.Ledger.Permissions;
using AbpAdmin.Ledger.Posting;
using AbpAdmin.Ledger.Services.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Volo.Abp;

namespace AbpAdmin.Ledger.Services;

public class FinDemoEventAppService : FinanceAppServiceBase
{
    private readonly LedgerPostingEngine _engine;
    private readonly IWebHostEnvironment _env;

    public FinDemoEventAppService(LedgerPostingEngine engine, IWebHostEnvironment env)
    {
        _engine = engine;
        _env = env;
    }

    public virtual async Task<PostResultDto> CreateAsync(PostDemoEventInput input)
    {
        if (!_env.IsDevelopment())
        {
            throw new BusinessException(FinanceErrorCodes.InvalidEvent)
                .WithData("Field", "demo event posting is only available in Development");
        }

        await RequireAnyAsync(null, FinancePermissions.Adjust.Create);
        if (string.IsNullOrWhiteSpace(input.BizType) || !input.BizType.StartsWith("demo.", StringComparison.Ordinal))
        {
            throw new BusinessException(FinanceErrorCodes.InvalidEvent)
                .WithData("Field", "BizType must start with demo.");
        }

        var id = await _engine.PostAsync(new FinanceBizEvent(
            input.BizType, input.BizRefId, input.Phase, input.Currency, input.Amount,
            input.UserId, input.AgentId, Dimensions: input.Dimensions, Summary: input.Summary,
            OperatorId: CurrentUser.Id, BatchKey: input.BatchKey));
        return new PostResultDto { VoucherId = id };
    }
}
