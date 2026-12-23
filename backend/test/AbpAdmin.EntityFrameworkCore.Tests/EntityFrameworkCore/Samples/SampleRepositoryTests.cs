using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Samples;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class SampleRepositoryTests : AbpAdminEntityFrameworkCoreTestBase
{
    private readonly IRepository<IdentityUser, Guid> _appUserRepository;

    public SampleRepositoryTests()
    {
        _appUserRepository = GetRequiredService<IRepository<IdentityUser, Guid>>();
    }

    [Fact]
    public async Task Should_Query_AppUser()
    {
        await WithUnitOfWorkAsync(async () =>
        {
                var adminUser = await _appUserRepository
                .FirstOrDefaultAsync(u => u.UserName == "superadmin");

                adminUser.ShouldNotBeNull();
        });
    }
}
