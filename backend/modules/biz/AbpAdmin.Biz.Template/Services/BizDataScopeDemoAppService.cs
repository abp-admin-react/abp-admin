using AbpAdmin.Grids;
using System;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Entities;
using AbpAdmin.Biz.Template.Localization;
using AbpAdmin.Biz.Template.Permissions;
using AbpAdmin.Biz.Template.Services.Dtos;
using AbpAdmin.DataScopes;
using AbpAdmin.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Validation;

namespace AbpAdmin.Biz.Template.Services;

[Authorize(BizTemplatePermissions.DataScopeDemo.Default)]
public class BizDataScopeDemoAppService : ApplicationService, IBizDataScopeDemoAppService
{
    private static readonly string[] SortableFields =
    [
        nameof(BizDataScopeDemo.Name),
        nameof(BizDataScopeDemo.OrganizationUnitId),
        nameof(BizDataScopeDemo.CreationTime)
    ];

    private readonly IRepository<BizDataScopeDemo, Guid> _repository;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;
    private readonly ICurrentDataScopeState _dataScopeState;
    private readonly IStringLocalizer<AbpAdminResource> _frameworkLocalizer;

    public BizDataScopeDemoAppService(
        IRepository<BizDataScopeDemo, Guid> repository,
        IOrganizationUnitRepository organizationUnitRepository,
        ICurrentDataScopeState dataScopeState,
        IStringLocalizer<AbpAdminResource> frameworkLocalizer)
    {
        _repository = repository;
        _organizationUnitRepository = organizationUnitRepository;
        _dataScopeState = dataScopeState;
        _frameworkLocalizer = frameworkLocalizer;
        LocalizationResource = typeof(BizTemplateResource);
    }

    public virtual async Task<PagedResultDto<BizDataScopeDemoDto>> QueryAsync(GridQueryInput input)
    {
        var rows = await _repository.GetQueryableAsync();
        var grid = new GridQueryDefinition<BizDataScopeDemo>()
            .SearchableField("name", x => x.Name)
            .SearchableField("organizationUnitId", x => x.OrganizationUnitId)
            .Field("creationTime", x => x.CreationTime);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "creationTime", true, x => x.Id,
            x => ObjectMapper.Map<BizDataScopeDemo, BizDataScopeDemoDto>(x));
        return new PagedResultDto<BizDataScopeDemoDto>(page.TotalCount, page.Items);
    }

    public async Task<PagedResultDto<BizDataScopeDemoDto>> GetListAsync(PagedAndSortedResultRequestDto input)
    {
        if (!SortingWhitelist.IsValid(input.Sorting, SortableFields))
        {
            throw new AbpValidationException(
                _frameworkLocalizer["AbpAdmin:InvalidSortingFormat", input.Sorting ?? string.Empty]);
        }

        var queryable = await _repository.GetQueryableAsync();

        var totalCount = await AsyncExecuter.CountAsync(queryable);

        var items = await AsyncExecuter.ToListAsync(
            queryable
                .OrderBy(input.Sorting ?? nameof(BizDataScopeDemo.CreationTime) + " desc")
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
        );

        return new PagedResultDto<BizDataScopeDemoDto>(
            totalCount,
            items.Select(x => ObjectMapper.Map<BizDataScopeDemo, BizDataScopeDemoDto>(x)).ToList()
        );
    }

    public async Task<BizDataScopeDemoDto> CreateAsync(CreateBizDataScopeDemoDto input)
    {
        await EnsureOrganizationUnitAllowedAsync(input.OrganizationUnitId);

        var entity = new BizDataScopeDemo(
            GuidGenerator.Create(),
            input.Name,
            input.OrganizationUnitId
        );

        await _repository.InsertAsync(entity);

        return ObjectMapper.Map<BizDataScopeDemo, BizDataScopeDemoDto>(entity);
    }

    public async Task DeleteAsync(Guid id)
    {
        await _repository.DeleteAsync(id);
    }

    private async Task EnsureOrganizationUnitAllowedAsync(Guid? organizationUnitId)
    {
        if (organizationUnitId is not { } ouId)
        {
            return;
        }

        if (_dataScopeState.IsAll)
        {
            if (await _organizationUnitRepository.FindAsync(ouId) == null)
            {
                throw new UserFriendlyException(L["BizDataScope:OrganizationUnitNotFound"]);
            }

            return;
        }

        if (!_dataScopeState.OrganizationUnitIds.Contains(ouId))
        {
            throw new UserFriendlyException(L["BizDataScope:OrganizationUnitOutOfScope"]);
        }
    }
}
