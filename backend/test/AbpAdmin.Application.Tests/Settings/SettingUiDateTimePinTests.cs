using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using EasyAbp.Abp.SettingUi;
using Microsoft.Extensions.FileProviders;
using Shouldly;
using Volo.Abp.Modularity;
using Volo.Abp.Settings;
using Volo.Abp.VirtualFileSystem;
using Xunit;

namespace AbpAdmin.Settings;

public abstract class SettingUiDateTimePinTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ISettingDefinitionManager _settingDefinitionManager;
    private readonly IVirtualFileProvider _virtualFileProvider;

    protected SettingUiDateTimePinTests()
    {
        _settingDefinitionManager = GetRequiredService<ISettingDefinitionManager>();
        _virtualFileProvider = GetRequiredService<IVirtualFileProvider>();
    }

    [Fact]
    public async Task No_Setting_Should_Declare_DateTime_Type_In_Definition_Properties()
    {
        var definitions = await _settingDefinitionManager.GetAllAsync();

        var offenders = definitions
            .Where(d => d.Properties.TryGetValue(SettingUiConst.Type, out var type)
                        && type?.ToString()?.Equals(SettingUiConst.Components.DateTime, System.StringComparison.OrdinalIgnoreCase) == true)
            .Select(d => d.Name)
            .ToList();

        offenders.ShouldBeEmpty(
            "以下设置项声明了 dateTime 类型，会踩中上游 SetSettingValuesAsync 的 return-中断 bug" +
            "（详见类注释）。要么换类型，要么整体覆写 SetSettingValuesAsync 修复后再用：\n" +
            string.Join("\n", offenders));
    }

    [Fact]
    public void No_Setting_Properties_File_Should_Declare_DateTime_Type()
    {
        var offenders = _virtualFileProvider
            .GetDirectoryContents(SettingUiConst.SettingPropertiesFileFolder)
            .Where(f => f.Name.EndsWith(".json"))
            .SelectMany(f => ParseTypeProperties(f)
                .Where(kv => kv.Value.Equals(SettingUiConst.Components.DateTime, System.StringComparison.OrdinalIgnoreCase))
                .Select(kv => $"{f.Name}:{kv.Key}"))
            .ToList();

        offenders.ShouldBeEmpty(
            "以下 SettingProperties 文件里的设置项声明了 dateTime 类型（上游 return-中断 bug，见类注释）：\n" +
            string.Join("\n", offenders));
    }

    private static Dictionary<string, string> ParseTypeProperties(IFileInfo file)
    {
        using var stream = file.CreateReadStream();
        using var reader = new StreamReader(stream);
        using var json = JsonDocument.Parse(reader.ReadToEnd());

        var result = new Dictionary<string, string>();
        foreach (var setting in json.RootElement.EnumerateObject())
        {
            if (setting.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var prop in setting.Value.EnumerateObject())
            {
                if (prop.Name == SettingUiConst.Type && prop.Value.ValueKind == JsonValueKind.String)
                {
                    result[setting.Name] = prop.Value.GetString()!;
                }
            }
        }

        return result;
    }
}
