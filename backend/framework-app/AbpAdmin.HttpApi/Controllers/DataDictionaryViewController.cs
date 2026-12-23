using AbpAdmin.Grids;
using System.Threading.Tasks;
using AbpAdmin.DataDictionaries;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;

namespace AbpAdmin.Controllers;

/// <summary>按编码管理字典。ABP 约定路由只识别 id，显式路由用于保留编码路径。</summary>
[Route("api/app/data-dictionary-view")]
public class DataDictionaryViewController : AbpAdminController
{
    private readonly IDataDictionaryViewAppService _dataDictionaryViewAppService;

    public DataDictionaryViewController(IDataDictionaryViewAppService dataDictionaryViewAppService)
    {
        _dataDictionaryViewAppService = dataDictionaryViewAppService;
    }

    [HttpPost("query")]
    public Task<PagedResultDto<DataDictionaryListItemDto>> QueryAsync([FromBody] GridQueryInput input) =>
        _dataDictionaryViewAppService.QueryAsync(input);

    /// <summary>字典分页列表（管理页左列；不含 Items）。按 Code 排序，需要 DataDictionary.Default 权限。</summary>
    [HttpGet]
    public async Task<PagedResultDto<DataDictionaryListItemDto>> GetListAsync(
        [FromQuery] PagedResultRequestDto input)
    {
        return await _dataDictionaryViewAppService.GetListAsync(input);
    }

    /// <summary>按字典编码取合并视图（带 isStatic 与 tagType）。所有登录用户可读。</summary>
    [HttpGet("{code}")]
    public async Task<DataDictionaryViewDto?> GetAsync(string code)
    {
        return await _dataDictionaryViewAppService.GetAsync(code);
    }

    /// <summary>创建非静态字典（静态字典只能由代码定义，API 不开放 IsStatic）。需要 Create 权限。</summary>
    [HttpPost]
    public async Task<DataDictionaryViewDto> CreateAsync([FromBody] CreateDataDictionaryInput input)
    {
        return await _dataDictionaryViewAppService.CreateAsync(input);
    }

    /// <summary>
    /// 删除字典（静态字典拒绝；非静态字典的展示元数据行随删）。需要 Delete 权限。
    /// </summary>
    [HttpDelete("{code}")]
    public async Task DeleteAsync(string code)
    {
        await _dataDictionaryViewAppService.DeleteAsync(code);
    }

    /// <summary>全量保存字典和展示元数据。省略的非静态项会被删除，静态字典禁止更改项结构。</summary>
    [HttpPut("{dictionaryCode}/items")]
    public async Task<DataDictionaryViewDto> SaveItemsAsync(
        string dictionaryCode,
        [FromBody] SaveDataDictionaryItemsInput input)
    {
        return await _dataDictionaryViewAppService.SaveItemsAsync(dictionaryCode, input);
    }
}
