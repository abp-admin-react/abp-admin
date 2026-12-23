using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Configuration;
using AbpAdmin.Biz.Template.Entities;
using AbpAdmin.Biz.Template.Localization;
using AbpAdmin.Biz.Template.Permissions;
using AbpAdmin.Biz.Template.Services.Dtos;
using AbpAdmin.Biz.Template.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;

namespace AbpAdmin.Biz.Template.Services;

[Authorize(BizTemplatePermissions.Projects.Default)]
public class BizProjectAppService : ApplicationService, IBizProjectAppService
{
    private readonly IRepository<BizProject, Guid> _bizProjectRepository;
    private readonly IBizProjectAccessService _bizProjectAccessService;
    private readonly BizTemplateOptions _bizTemplateOptions;

    public BizProjectAppService(
        IRepository<BizProject, Guid> bizProjectRepository,
        IBizProjectAccessService bizProjectAccessService,
        IOptions<BizTemplateOptions> bizTemplateOptions)
    {
        _bizProjectRepository = bizProjectRepository;
        _bizProjectAccessService = bizProjectAccessService;
        _bizTemplateOptions = bizTemplateOptions.Value;
        LocalizationResource = typeof(BizTemplateResource);
    }

    public async Task<PagedResultDto<BizProjectDto>> GetListAsync(PagedAndSortedResultRequestDto input)
    {
        var pageSize = Math.Clamp(input.MaxResultCount, 1, Math.Max(1, _bizTemplateOptions.MaxPageSize));

        var query = (await _bizProjectRepository.GetQueryableAsync())
            .OrderByDescending(x => x.CreationTime)
            .Skip(input.SkipCount)
            .Take(pageSize);

        var totalCount = await _bizProjectRepository.GetCountAsync();
        var items = await AsyncExecuter.ToListAsync(query);
        var dtos = items.Select(x => ObjectMapper.Map<BizProject, BizProjectDto>(x)).ToList();

        return new PagedResultDto<BizProjectDto>(totalCount, dtos);
    }

    public async Task<BizProjectDto> GetAsync(Guid id)
    {
        var project = await _bizProjectAccessService.GetRequiredAsync(id);
        return ObjectMapper.Map<BizProject, BizProjectDto>(project);
    }

    [Authorize(BizTemplatePermissions.Projects.Create)]
    public async Task<BizProjectDto> CreateAsync(CreateUpdateBizProjectDto input)
    {
        var maxProjects = await GetMaxProjectsPerUserAsync();
        if (maxProjects > 0 &&
            await _bizProjectRepository.CountAsync(p => p.CreatorId == CurrentUser.Id) >= maxProjects)
        {
            throw new UserFriendlyException(L["BizProject:QuotaExceeded", maxProjects]);
        }

        var project = new BizProject(GuidGenerator.Create(), input.Name, input.Description, input.IsActive);
        await _bizProjectRepository.InsertAsync(project, autoSave: true);
        return ObjectMapper.Map<BizProject, BizProjectDto>(project);
    }

    [Authorize(BizTemplatePermissions.Projects.Update)]
    public async Task<BizProjectDto> UpdateAsync(Guid id, CreateUpdateBizProjectDto input)
    {
        var project = await _bizProjectRepository.GetAsync(id);

        project.SetName(input.Name);
        project.SetDescription(input.Description);
        project.SetIsActive(input.IsActive);

        await _bizProjectRepository.UpdateAsync(project, autoSave: true);
        return ObjectMapper.Map<BizProject, BizProjectDto>(project);
    }

    [Authorize(BizTemplatePermissions.Projects.Delete)]
    public async Task DeleteAsync(Guid id)
    {
        await _bizProjectRepository.DeleteAsync(id);
    }

    private async Task<int> GetMaxProjectsPerUserAsync()
    {
        var rawValue = await SettingProvider.GetOrNullAsync(BizTemplateSettings.Project.MaxProjectsPerUser);
        return int.TryParse(rawValue, out var maxProjects) && maxProjects >= 0
            ? maxProjects
            : BizTemplateSettings.Project.DefaultMaxProjectsPerUser;
    }
}
