using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.ClientErrors;
using AbpAdmin.Biz.Template.Entities;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace AbpAdmin.Biz.Template.Services;

public class BizProjectAccessService : IBizProjectAccessService, ITransientDependency
{
    private readonly IRepository<BizProject, Guid> _bizProjectRepository;

    public BizProjectAccessService(IRepository<BizProject, Guid> bizProjectRepository)
    {
        _bizProjectRepository = bizProjectRepository;
    }

    public async Task<BizProject> GetRequiredAsync(Guid id)
    {
        return await _bizProjectRepository.FindAsync(id)
            ?? throw new EntityNotFoundException(typeof(BizProject), id);
    }

    public async Task<BizProject> GetOwnedActiveAsync(Guid id, Guid ownerUserId)
    {
        var project = await _bizProjectRepository.FindAsync(id);
        if (project is null || project.CreatorId != ownerUserId || !project.IsActive)
        {
            throw new BusinessException(BizTemplateClientErrorCodes.ProjectUnavailable);
        }

        return project;
    }

    public async Task<List<BizProject>> GetOwnedListAsync(Guid ownerUserId)
    {
        var items = await _bizProjectRepository.GetListAsync(
            project => project.CreatorId == ownerUserId && project.IsActive);
        return items
            .OrderByDescending(project => project.CreationTime)
            .ToList();
    }
}
