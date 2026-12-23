using System;
using AbpAdmin.Webhooks.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore;

public class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void AbpAdmin_Factory_Resolves_Configuration_Without_Path_Rot()
    {
        var ex = Record.Exception(() => new AbpAdminDbContextFactory().CreateDbContext(Array.Empty<string>()));
        AssertPathRotOnly(ex);
    }

    [Fact]
    public void Webhooks_Factory_Resolves_Configuration_Without_Path_Rot()
    {
        var ex = Record.Exception(() => new WebhooksDbContextFactory().CreateDbContext(Array.Empty<string>()));
        AssertPathRotOnly(ex);
    }

    private static void AssertPathRotOnly(Exception? ex)
    {
        if (ex == null)
        {
            return;
        }

        ex.ShouldBeOfType<InvalidOperationException>();
        ex.Message.ShouldContain("ConnectionStrings:Default");
    }
}
