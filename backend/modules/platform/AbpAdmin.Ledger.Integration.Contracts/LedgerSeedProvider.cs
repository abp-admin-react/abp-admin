using System.Collections.Generic;

namespace AbpAdmin.Ledger.Integration.Contracts;

public record LedgerAccountSeed(string Code, string Name, FinAccountType Type, FinNormalSide Side);

public record LedgerRuleSeed(string BizType, string Phase, string Description, string TemplateJson, int Version = 1);

/// <summary>框架只初始化通用科目和模板。业务模块须注册自己的种子提供者，宿主未加载该模块时新库缺少对应的过账规则。</summary>
public interface ILedgerSeedProvider
{
    IEnumerable<LedgerAccountSeed> Accounts { get; }

    IEnumerable<LedgerRuleSeed> Rules { get; }
}
