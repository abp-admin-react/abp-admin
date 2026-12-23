using System;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Editions;

public interface IEditionAppService : IApplicationService
{
    Task<PagedResultDto<EditionDto>> QueryAsync(GridQueryInput input);

    Task<PagedResultDto<EditionDto>> GetListAsync(PagedAndSortedResultRequestDto input);

    Task<ListResultDto<EditionDto>> GetLookupAsync();

    Task<EditionDto> CreateAsync(CreateEditionDto input);

    Task<EditionDto> UpdateAsync(Guid id, UpdateEditionDto input);

    /// <summary>删除版本并将租户迁至指定版本。未指定替代版本时清空原分配。</summary>
    Task DeleteAsync(Guid id, DeleteEditionInput input);

    /// <summary>
    /// 该版本下的租户数量（删除确认弹窗展示受影响租户数用）。
    /// </summary>
    Task<int> GetTenantCountAsync(Guid id);

    Task SetTenantEditionAsync(Guid tenantId, Guid? editionId);
}
