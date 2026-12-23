using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Ordering;

public class OrderingJobSeedTests : OrderingTestBase
{
    [Fact]
    public async Task Host_Seed_Inserts_Job_Row_Disabled()
    {
        using (var scope = ServiceProvider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IDataSeeder>()
                .SeedAsync(new DataSeedContext(tenantId: null));
        }

        var job = await GetJobRowAsync(null, ScheduledJobConsts.OrderStatusSyncJobType);
        job.ShouldNotBeNull();
        job.IsEnabled.ShouldBeFalse();
        job.TenantId.ShouldBeNull();
    }

    [Fact]
    public async Task Tenant_Seed_Produces_No_Job_Row()
    {
        var tenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        using (var scope = ServiceProvider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IDataSeeder>()
                .SeedAsync(new DataSeedContext(tenantId: tenantId));
        }

        (await GetJobRowAsync(tenantId, ScheduledJobConsts.OrderStatusSyncJobType)).ShouldBeNull();
    }

    [Fact]
    public void Job_Type_Is_Registered_In_HostOnly_Guard_Set()
    {
        HostOnlyScheduledJobTypes.All.ShouldContain(ScheduledJobConsts.OrderStatusSyncJobType);
    }

    private async Task<AbpAdmin.ScheduledJobs.ScheduledJob?> GetJobRowAsync(Guid? tenantId, string jobType)
    {
        using var uow = ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin();
        var repository = ServiceProvider.GetRequiredService<IRepository<AbpAdmin.ScheduledJobs.ScheduledJob, Guid>>();
        using (ServiceProvider.GetRequiredService<IDataFilter>().Disable<IMultiTenant>())
        {
            var rows = await repository.GetListAsync(j => j.JobType == jobType);
            await uow.CompleteAsync();
            return rows.FirstOrDefault(j => j.TenantId == tenantId);
        }
    }
}
