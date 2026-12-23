using System;
using System.Collections.Generic;

namespace AbpAdmin.Ledger.Configuration;

public class LedgerOptions
{
    public const string SectionName = "Ledger";

    public bool Enabled { get; set; } = true;

    /// <summary>未列出的业务类型默认允许过账。若要暂停某类业务，须显式把对应的 Ledger:BizTypes 设置为 false。</summary>
    public Dictionary<string, bool> BizTypes { get; set; } = new(StringComparer.Ordinal);
}
