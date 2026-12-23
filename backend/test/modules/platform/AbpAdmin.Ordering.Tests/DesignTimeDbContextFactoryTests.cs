using System;
using AbpAdmin.Ordering.Data;
using Shouldly;
using Xunit;

namespace AbpAdmin.Ordering;

public class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void Ordering_Factory_Resolves_Configuration_Without_Path_Rot()
    {
        var ex = Record.Exception(() => new OrderingDbContextFactory().CreateDbContext(Array.Empty<string>()));

        if (ex == null)
        {
            return;
        }

        ex.ShouldBeOfType<InvalidOperationException>();
        ex.Message.ShouldContain("ConnectionStrings:Default");
    }
}
