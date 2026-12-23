using System;
using AbpAdmin.Collection.Data;
using Shouldly;
using Xunit;

namespace AbpAdmin.Collection;

public class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void Collection_Factory_Resolves_Configuration_Without_Path_Rot()
    {
        var ex = Record.Exception(() => new CollectionDbContextFactory().CreateDbContext(Array.Empty<string>()));

        if (ex == null)
        {
            return;
        }

        ex.ShouldBeOfType<InvalidOperationException>();
        ex.Message.ShouldContain("ConnectionStrings:Default");
    }
}
