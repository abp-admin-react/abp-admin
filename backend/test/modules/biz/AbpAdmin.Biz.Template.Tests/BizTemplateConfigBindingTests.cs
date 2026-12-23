using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AbpAdmin.Biz.Template.Configuration;

public class BizTemplateConfigBindingTests : BizTemplateTestBase
{
    [Fact]
    public void Options_Should_Bind_From_Module_Baseline_Json()
    {
        var options = GetRequiredService<IOptions<BizTemplateOptions>>().Value;

        options.MaxPageSize.ShouldBe(100);
        options.SeedSampleData.ShouldBeTrue();
        options.EnableClientErrorSample.ShouldBeFalse();
    }
}
