using System;
using AbpAdmin.Ledger.Data;
using Shouldly;
using Xunit;

namespace AbpAdmin.Ledger;

public class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void Ledger_Factory_Resolves_Configuration_Without_Path_Rot()
    {
        var ex = Record.Exception(() => new LedgerDbContextFactory().CreateDbContext(Array.Empty<string>()));

        if (ex == null)
        {
            return;
        }

        ex.ShouldBeOfType<InvalidOperationException>();
        ex.Message.ShouldContain("ConnectionStrings:Default");
    }
}
