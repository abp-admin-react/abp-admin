using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Xunit;

namespace AbpAdmin.Biz.Template.Data;

public class BizTemplateDataSeedContributorTests : BizTemplateTestBase
{
    [Fact]
    public async Task Seed_Should_Skip_When_SampleData_Disabled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await ServiceProvider.GetRequiredService<IRepository<Entities.BizProject, Guid>>()
                .DeleteAsync(x => true, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var repository = ServiceProvider.GetRequiredService<IRepository<Entities.BizProject, Guid>>();
            var contributor = new BizTemplateDataSeedContributor(
                repository,
                ServiceProvider.GetRequiredService<IGuidGenerator>(),
                Options.Create(new Configuration.BizTemplateOptions { SeedSampleData = false }));

            await contributor.SeedAsync(new DataSeedContext(null));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await ServiceProvider.GetRequiredService<IRepository<Entities.BizProject, Guid>>()
                .GetCountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Seed_Should_Be_Idempotent_When_Enabled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await ServiceProvider.GetRequiredService<IRepository<Entities.BizProject, Guid>>()
                .DeleteAsync(x => true, autoSave: true);
        });

        for (var round = 0; round < 2; round++)
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var contributor = new BizTemplateDataSeedContributor(
                    ServiceProvider.GetRequiredService<IRepository<Entities.BizProject, Guid>>(),
                    ServiceProvider.GetRequiredService<IGuidGenerator>(),
                    Options.Create(new Configuration.BizTemplateOptions { SeedSampleData = true }));

                await contributor.SeedAsync(new DataSeedContext(null));
            });
        }

        await WithUnitOfWorkAsync(async () =>
        {
            (await ServiceProvider.GetRequiredService<IRepository<Entities.BizProject, Guid>>()
                .GetCountAsync()).ShouldBe(1);
        });
    }
}
