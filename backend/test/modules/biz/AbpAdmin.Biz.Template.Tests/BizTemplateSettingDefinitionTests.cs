using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Localization;
using EasyAbp.Abp.SettingUi;
using Microsoft.Extensions.Localization;
using Shouldly;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Xunit;

namespace AbpAdmin.Biz.Template.Settings;

public class BizTemplateSettingDefinitionTests : BizTemplateTestBase
{
    private readonly ISettingDefinitionManager _definitionManager;
    private readonly ISettingProvider _settingProvider;
    private readonly ISettingManager _settingManager;

    public BizTemplateSettingDefinitionTests()
    {
        _definitionManager = GetRequiredService<ISettingDefinitionManager>();
        _settingProvider = GetRequiredService<ISettingProvider>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    [Fact]
    public async Task Definition_Should_Have_Default_And_Ui_Metadata()
    {
        var definition = await _definitionManager.GetAsync(BizTemplateSettings.Project.MaxProjectsPerUser);

        definition.DefaultValue.ShouldBe(BizTemplateSettings.Project.DefaultMaxProjectsPerUser.ToString());
        definition.Properties[SettingUiConst.Group1].ShouldBe(BizTemplateSettings.SettingUiGroup);
        definition.Properties[SettingUiConst.Type].ShouldBe(SettingUiConst.Components.Number);
    }

    [Fact]
    public async Task Setting_Default_Should_Resolve_Without_Stored_Value()
    {
        (await _settingProvider.GetOrNullAsync(BizTemplateSettings.Project.MaxProjectsPerUser))
            .ShouldBe(BizTemplateSettings.Project.DefaultMaxProjectsPerUser.ToString());
    }

    [Fact]
    public async Task Stored_Value_Should_Override_Default_And_Read_Back()
    {
        await _settingManager.SetGlobalAsync(BizTemplateSettings.Project.MaxProjectsPerUser, "5");

        (await _settingProvider.GetOrNullAsync(BizTemplateSettings.Project.MaxProjectsPerUser))
            .ShouldBe("5");
    }

    [Fact]
    public void Module_Localization_Keys_Should_Resolve()
    {
        var localizer = GetRequiredService<IStringLocalizer<BizTemplateResource>>();

        localizer["BizProject:QuotaExceeded"].Value.ShouldNotBe("BizProject:QuotaExceeded");
        localizer["DisplayName:BizTemplate.Project.MaxProjectsPerUser"].Value
            .ShouldNotBe("DisplayName:BizTemplate.Project.MaxProjectsPerUser");
        localizer["Description:BizTemplate.Project.MaxProjectsPerUser"].Value
            .ShouldNotBe("Description:BizTemplate.Project.MaxProjectsPerUser");
        localizer["BizTemplate"].Value.ShouldNotBe("BizTemplate");
    }
}
