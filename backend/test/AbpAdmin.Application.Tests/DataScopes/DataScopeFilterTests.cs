using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.DataScopes;

public abstract class DataScopeFilterTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IRepository<FrameworkDataScopeRecord, Guid> _demoRepository;
    private readonly ICurrentDataScopeState _dataScopeState;
    private readonly IDataFilter _dataFilter;

    protected DataScopeFilterTests()
    {
        _demoRepository = GetRequiredService<IRepository<FrameworkDataScopeRecord, Guid>>();
        _dataScopeState = GetRequiredService<ICurrentDataScopeState>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    private async Task<(Guid ouAId, Guid ouBId, Guid demoAId, Guid demoBId, Guid demoNullId)> SeedTestDataAsync()
    {
        var ouAId = Guid.NewGuid();
        var ouBId = Guid.NewGuid();
        var demoAId = Guid.NewGuid();
        var demoBId = Guid.NewGuid();
        var demoNullId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Disable<IDataScopeEnabled>())
            {
                await _demoRepository.InsertAsync(new FrameworkDataScopeRecord(demoAId, "Record-A", ouAId));
                await _demoRepository.InsertAsync(new FrameworkDataScopeRecord(demoBId, "Record-B", ouBId));
                await _demoRepository.InsertAsync(new FrameworkDataScopeRecord(demoNullId, "Record-Null", null));
            }
        });

        return (ouAId, ouBId, demoAId, demoBId, demoNullId);
    }

    [Fact]
    public async Task Should_Return_All_When_IsAll()
    {
        var (_, _, demoAId, demoBId, demoNullId) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: true,
            selfOnly: false,
            organizationUnitIds: Array.Empty<Guid>(),
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(3);
            list.ShouldContain(x => x.Id == demoAId);
            list.ShouldContain(x => x.Id == demoBId);
            list.ShouldContain(x => x.Id == demoNullId);
        }
    }

    [Fact]
    public async Task Should_Return_Only_Specified_Ou_When_CurrentOu()
    {
        var (ouAId, _, demoAId, demoBId, demoNullId) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: false,
            organizationUnitIds: new[] { ouAId },
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoAId);
            list.ShouldNotContain(x => x.Id == demoBId);
            list.ShouldNotContain(x => x.Id == demoNullId);
        }
    }

    [Fact]
    public async Task Should_Return_Only_Specified_Ou_When_Custom()
    {
        var (_, ouBId, demoAId, demoBId, demoNullId) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: false,
            organizationUnitIds: new[] { ouBId },
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoBId);
            list.ShouldNotContain(x => x.Id == demoAId);
            list.ShouldNotContain(x => x.Id == demoNullId);
        }
    }

    [Fact]
    public async Task Should_Return_Multiple_Ous_When_Custom_With_Multiple()
    {
        var (ouAId, ouBId, demoAId, demoBId, demoNullId) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: false,
            organizationUnitIds: new[] { ouAId, ouBId },
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(2);
            list.ShouldContain(x => x.Id == demoAId);
            list.ShouldContain(x => x.Id == demoBId);
            list.ShouldNotContain(x => x.Id == demoNullId);
        }
    }

    [Fact]
    public async Task Should_Return_Zero_When_Empty_Ou_List_FailClosed()
    {
        await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: false,
            organizationUnitIds: Array.Empty<Guid>(),
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Should_Return_Only_Self_Created_When_SelfOnly()
    {
        await SeedTestDataAsync();
        var userId = Guid.NewGuid();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: true,
            organizationUnitIds: Array.Empty<Guid>(),
            userId: userId)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Should_Return_Ou_Or_Self_When_SelfOnly_With_Ou()
    {
        var (ouAId, _, demoAId, _, _) = await SeedTestDataAsync();
        var userId = Guid.NewGuid();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: true,
            organizationUnitIds: new[] { ouAId },
            userId: userId)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoAId);
        }
    }

    [Fact]
    public async Task Should_Not_Leak_State_Between_Scopes()
    {
        var ouAId = (await SeedTestDataAsync()).ouAId;

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: true,
            selfOnly: false,
            organizationUnitIds: Array.Empty<Guid>(),
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(3);
        }

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: false,
            organizationUnitIds: new[] { ouAId },
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(1);
        }

        var defaultList = await _demoRepository.GetListAsync();
        defaultList.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Should_Bypass_Filter_When_DataFilter_Disabled()
    {
        var ouAId = (await SeedTestDataAsync()).ouAId;

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false,
            selfOnly: false,
            organizationUnitIds: new[] { ouAId },
            userId: null)))
        {
            var list = await _demoRepository.GetListAsync();
            list.Count.ShouldBe(1);

            using (_dataFilter.Disable<IDataScopeEnabled>())
            {
                var allList = await _demoRepository.GetListAsync();
                allList.Count.ShouldBe(3);
            }
        }
    }
}
