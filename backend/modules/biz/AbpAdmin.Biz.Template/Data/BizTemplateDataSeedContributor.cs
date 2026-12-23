using System;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Configuration;
using AbpAdmin.Biz.Template.Entities;
using Microsoft.Extensions.Options;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;

namespace AbpAdmin.Biz.Template.Data;

public class BizTemplateDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly IRepository<BizProject, Guid> _bizProjectRepository;
    private readonly IGuidGenerator _guidGenerator;
    private readonly BizTemplateOptions _bizTemplateOptions;

    public BizTemplateDataSeedContributor(
        IRepository<BizProject, Guid> bizProjectRepository,
        IGuidGenerator guidGenerator,
        IOptions<BizTemplateOptions> bizTemplateOptions)
    {
        _bizProjectRepository = bizProjectRepository;
        _guidGenerator = guidGenerator;
        _bizTemplateOptions = bizTemplateOptions.Value;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        if (!_bizTemplateOptions.SeedSampleData)
        {
            return;
        }

        if (await _bizProjectRepository.GetCountAsync() > 0)
        {
            return;
        }

        await _bizProjectRepository.InsertAsync(
            new BizProject(
                _guidGenerator.Create(),
                "示例项目",
                "AbpAdmin.Biz.Template 模块种子数据：复制本模块改名后替换为真实业务。"));
    }
}
