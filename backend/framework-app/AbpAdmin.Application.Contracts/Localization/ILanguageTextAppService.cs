using AbpAdmin.Grids;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Localization;

public interface ILanguageTextAppService : IApplicationService
{
    Task<PagedResultDto<LanguageTextDto>> QueryAsync(string cultureName, string? baseCultureName, bool onlyEmpty, GridQueryInput input);

    /// <summary>按目标文化查询静态文本和数据库覆盖。省略资源名时查询所有注册资源。</summary>
    Task<PagedResultDto<LanguageTextDto>> GetListAsync(GetLanguageTextsInput input);

    /// <summary>保存当前层的文本覆盖，空串表示显式标记为未翻译。仅接受已注册资源和有效文化名。</summary>
    Task<LanguageTextDto> UpdateAsync(UpdateLanguageTextDto input);

    /// <summary>恢复默认 = 仅删除当前上下文的覆盖行（host/租户各管各层），与列表 IsOverridden 同口径。</summary>
    Task RestoreToDefaultAsync(string resourceName, string cultureName, string name);

    /// <summary>注册资源名列表（与列表「空资源 = 全部」同一宇宙，来自 AbpLocalizationOptions）。</summary>
    Task<ListResultDto<string>> GetResourceNamesAsync();
}
