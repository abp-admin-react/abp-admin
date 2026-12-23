using System;
using AbpAdmin.Biz.Template.Data;
using Shouldly;
using Xunit;

namespace AbpAdmin.Biz.Template;

public class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void BizTemplate_Factory_Resolves_Configuration_Without_Path_Rot()
    {
        var ex = Record.Exception(() => new BizTemplateDbContextFactory().CreateDbContext(Array.Empty<string>()));

        if (ex == null)
        {
            return;
        }

        ex.ShouldBeOfType<InvalidOperationException>();
        ex.Message.ShouldContain("ConnectionStrings:Default");
    }
}
