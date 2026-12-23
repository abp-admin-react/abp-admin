using System.Threading.Tasks;
using AbpAdmin.Identity;
using EasyAbp.Abp.DataDictionary;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.DataDictionaries;

public abstract class DataDictionaryRenderTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IOptions<AbpDataDictionaryOptions> _options;
    private readonly IDataDictionaryRenderer _renderer;

    protected DataDictionaryRenderTests()
    {
        _options = GetRequiredService<IOptions<AbpDataDictionaryOptions>>();
        _renderer = GetRequiredService<IDataDictionaryRenderer>();
    }

    [Fact]
    public void Should_Have_Registered_Render_Rules_On_Startup()
    {
        _options.Value.Rules.Count.ShouldBeGreaterThan(0);
        _options.Value.Rules.ShouldContain(r => r.DtoType == typeof(UserExportRenderDto));
    }

    [Fact]
    public async Task Renderer_Should_Render_DisplayText_For_Export_Dto()
    {
        var rendered = await WithUnitOfWorkAsync(async () =>
            await _renderer.RenderAsync(new UserExportRenderDto
            {
                IsActiveCode = AbpAdminDictionaryCodes.EnabledStatusItems.Enabled
            }));

        rendered.IsActiveText.ShouldBe("启用");
    }
}
