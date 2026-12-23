using System;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Biz.Template.Entities;
using AbpAdmin.Biz.Template.Services;
using AbpAdmin.Biz.Template.Services.Dtos;
using AbpAdmin.DataScopes;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Xunit;

namespace AbpAdmin.Biz.Template.DataScopes;

public class BizDataScopeDemoFilterTests : BizTemplateTestBase
{
    private readonly IRepository<BizDataScopeDemo, Guid> _repository;
    private readonly IBizDataScopeDemoAppService _appService;
    private readonly ICurrentDataScopeState _dataScopeState;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    public BizDataScopeDemoFilterTests()
    {
        _repository = GetRequiredService<IRepository<BizDataScopeDemo, Guid>>();
        _appService = GetRequiredService<IBizDataScopeDemoAppService>();
        _dataScopeState = GetRequiredService<ICurrentDataScopeState>();
        _dataFilter = GetRequiredService<IDataFilter>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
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
                await _repository.InsertAsync(new BizDataScopeDemo(demoAId, "Biz-Demo-A", ouAId));
                await _repository.InsertAsync(new BizDataScopeDemo(demoBId, "Biz-Demo-B", ouBId));
                await _repository.InsertAsync(new BizDataScopeDemo(demoNullId, "Biz-Demo-Null", null));
            }
        });

        return (ouAId, ouBId, demoAId, demoBId, demoNullId);
    }

    [Fact]
    public async Task Should_Return_All_When_IsAll()
    {
        var (_, _, demoAId, demoBId, demoNullId) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: true, selfOnly: false, organizationUnitIds: Array.Empty<Guid>(), userId: null)))
        {
            var list = await _repository.GetListAsync();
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
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId }, userId: null)))
        {
            var list = await _repository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoAId);
            list.ShouldNotContain(x => x.Id == demoBId);
            list.ShouldNotContain(x => x.Id == demoNullId);
        }
    }

    [Fact]
    public async Task Should_Return_Multiple_Ous_When_Custom_With_Multiple()
    {
        var (ouAId, ouBId, demoAId, demoBId, demoNullId) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId, ouBId }, userId: null)))
        {
            var list = await _repository.GetListAsync();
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
            isAll: false, selfOnly: false, organizationUnitIds: Array.Empty<Guid>(), userId: null)))
        {
            var list = await _repository.GetListAsync();
            list.Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Should_Return_Only_Self_Created_When_SelfOnly()
    {
        var userAId = Guid.NewGuid();
        var userBId = Guid.NewGuid();
        var demoOfA = Guid.NewGuid();
        var demoOfB = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Disable<IDataScopeEnabled>())
            {
                using (_currentPrincipalAccessor.Change(CreatePrincipal(userAId)))
                {
                    await _repository.InsertAsync(new BizDataScopeDemo(demoOfA, "Biz-Demo-Of-A", null));
                }

                using (_currentPrincipalAccessor.Change(CreatePrincipal(userBId)))
                {
                    await _repository.InsertAsync(new BizDataScopeDemo(demoOfB, "Biz-Demo-Of-B", null));
                }
            }
        });

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: true, organizationUnitIds: Array.Empty<Guid>(), userId: userAId)))
        {
            var list = await _repository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoOfA);
        }
    }

    [Fact]
    public async Task Should_Return_Ou_Or_Self_When_SelfOnly_With_Ou()
    {
        var (ouAId, _, demoAId, _, _) = await SeedTestDataAsync();
        var userId = Guid.NewGuid();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: true, organizationUnitIds: new[] { ouAId }, userId: userId)))
        {
            var list = await _repository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoAId);
        }
    }

    [Fact]
    public async Task Should_Not_Leak_State_Between_Scopes()
    {
        var (ouAId, _, _, _, _) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: true, selfOnly: false, organizationUnitIds: Array.Empty<Guid>(), userId: null)))
        {
            (await _repository.GetListAsync()).Count.ShouldBe(3);
        }

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId }, userId: null)))
        {
            (await _repository.GetListAsync()).Count.ShouldBe(1);
        }

        (await _repository.GetListAsync()).Count.ShouldBe(0);
    }

    [Fact]
    public async Task Should_Bypass_Filter_When_DataFilter_Disabled()
    {
        var (ouAId, _, _, _, _) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId }, userId: null)))
        {
            var list = await _repository.GetListAsync();
            list.Count.ShouldBe(1);

            using (_dataFilter.Disable<IDataScopeEnabled>())
            {
                var allList = await _repository.GetListAsync();
                allList.Count.ShouldBe(3);
            }
        }
    }

    [Fact]
    public async Task Should_Filter_Through_AppService_List()
    {
        var (ouAId, _, _, _, _) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId }, userId: null)))
        {
            var result = await _appService.GetListAsync(new PagedAndSortedResultRequestDto
            {
                SkipCount = 0,
                MaxResultCount = 100,
            });
            result.TotalCount.ShouldBe(1);
            result.Items.ShouldAllBe(x => x.OrganizationUnitId == ouAId);
        }
    }

    [Fact]
    public async Task Should_Auto_Fill_Organization_Unit_On_Create()
    {
        var (ouAId, _, _, _, _) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId }, userId: null)))
        {
            var created = await _appService.CreateAsync(new CreateBizDataScopeDemoDto { Name = "AutoFill" });
            created.OrganizationUnitId.ShouldBe(ouAId);
        }
    }

    [Fact]
    public async Task Should_Keep_Explicit_Organization_Unit_On_Create()
    {
        var (ouAId, ouBId, _, _, _) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId, ouBId }, userId: null)))
        {
            var created = await _appService.CreateAsync(new CreateBizDataScopeDemoDto
            {
                Name = "Explicit",
                OrganizationUnitId = ouBId,
            });
            created.OrganizationUnitId.ShouldBe(ouBId);
        }
    }

    [Fact]
    public async Task Should_Reject_Organization_Unit_Out_Of_Scope_On_Create()
    {
        var (ouAId, ouBId, _, _, _) = await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId }, userId: null)))
        {
            await Should.ThrowAsync<UserFriendlyException>(() =>
                _appService.CreateAsync(new CreateBizDataScopeDemoDto
                {
                    Name = "OutOfScope",
                    OrganizationUnitId = ouBId,
                }));
        }
    }

    [Fact]
    public async Task Should_Reject_Nonexistent_Organization_Unit_When_IsAll_On_Create()
    {
        await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: true, selfOnly: false, organizationUnitIds: Array.Empty<Guid>(), userId: null)))
        {
            await Should.ThrowAsync<UserFriendlyException>(() =>
                _appService.CreateAsync(new CreateBizDataScopeDemoDto
                {
                    Name = "Nonexistent",
                    OrganizationUnitId = Guid.NewGuid(),
                }));
        }
    }

    [Fact]
    public async Task Should_Throw_When_Organization_Unresolvable()
    {
        await SeedTestDataAsync();

        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: Array.Empty<Guid>(), userId: null)))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                _appService.CreateAsync(new CreateBizDataScopeDemoDto { Name = "Unresolvable" }));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.CannotResolveOrganizationUnit);
        }
    }

    [Fact]
    public async Task Should_Filter_By_Tenant_And_Ou_Together()
    {
        var (ouAId, ouBId, _, _, _) = await SeedTestDataAsync();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var demoTenantA = Guid.NewGuid();
        var demoTenantB = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Disable<IDataScopeEnabled>())
            {
                using (_currentTenant.Change(tenantA))
                {
                    await _repository.InsertAsync(new BizDataScopeDemo(demoTenantA, "Biz-Demo-TenantA", ouAId));
                }

                using (_currentTenant.Change(tenantB))
                {
                    await _repository.InsertAsync(new BizDataScopeDemo(demoTenantB, "Biz-Demo-TenantB", ouBId));
                }
            }
        });

        using (_currentTenant.Change(tenantA))
        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouAId }, userId: null)))
        {
            var list = await _repository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoTenantA);
        }

        using (_currentTenant.Change(tenantB))
        using (_dataScopeState.Change(new DataScopeSnapshot(
            isAll: false, selfOnly: false, organizationUnitIds: new[] { ouBId }, userId: null)))
        {
            var list = await _repository.GetListAsync();
            list.Count.ShouldBe(1);
            list.ShouldContain(x => x.Id == demoTenantB);
        }
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(AbpClaimTypes.UserId, userId.ToString()) },
            authenticationType: "Testing"));
    }
}
