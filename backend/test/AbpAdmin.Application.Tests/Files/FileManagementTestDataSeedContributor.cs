using System;
using System.Threading.Tasks;
using EasyAbp.FileManagement.Users;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace AbpAdmin.Files;

public class FileManagementTestDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    public const string TestUserName = "admin";
    public const string TestUserEmail = "admin@abp.io";

    private static readonly Guid TestUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    private readonly IFileUserRepository _fileUserRepository;
    private readonly IDataFilter _dataFilter;

    public FileManagementTestDataSeedContributor(
        IFileUserRepository fileUserRepository,
        IDataFilter dataFilter)
    {
        _fileUserRepository = fileUserRepository;
        _dataFilter = dataFilter;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            if (await _fileUserRepository.FindAsync(TestUserId) != null)
            {
                return;
            }
        }

        var userData = new UserData(
            TestUserId,
            TestUserName,
            email: TestUserEmail,
            name: TestUserName,
            surname: TestUserName,
            emailConfirmed: true,
            phoneNumber: null,
            phoneNumberConfirmed: false,
            tenantId: context.TenantId,
            isActive: true);

        await _fileUserRepository.InsertAsync(new FileUser(userData));
    }
}
