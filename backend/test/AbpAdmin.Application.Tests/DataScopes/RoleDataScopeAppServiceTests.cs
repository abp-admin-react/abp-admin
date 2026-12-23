using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.HttpApi.ClientErrors;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Volo.Abp.Validation;
using Xunit;

namespace AbpAdmin.DataScopes;

public abstract class RoleDataScopeAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IRoleDataScopeAppService _appService;
    private readonly IIdentityRoleRepository _roleRepository;
    private readonly IRepository<RoleDataScope, Guid> _scopeRepository;
    private readonly OrganizationUnitManager _ouManager;
    private readonly ICurrentPrincipalAccessor _principalAccessor;

    protected RoleDataScopeAppServiceTests()
    {
        _appService = GetRequiredService<IRoleDataScopeAppService>();
        _roleRepository = GetRequiredService<IIdentityRoleRepository>();
        _scopeRepository = GetRequiredService<IRepository<RoleDataScope, Guid>>();
        _ouManager = GetRequiredService<OrganizationUnitManager>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private async Task<string> EnsureRoleAsync(string roleName)
    {
        var role = new IdentityRole(Guid.NewGuid(), roleName);
        await WithUnitOfWorkAsync(() => _roleRepository.InsertAsync(role, autoSave: true));
        return role.Name!;
    }

    private static RoleDataScope CreateCustomScope(string roleName, params Guid[] ouIds)
    {
        var scope = new RoleDataScope(Guid.NewGuid(), roleName, DataScopeTypeEnum.Custom);
        foreach (var ouId in ouIds)
        {
            scope.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(scope.Id, ouId));
        }

        return scope;
    }

    private IDisposable AsOperator(params string[] roleNames)
    {
        var claims = new List<Claim>
        {
            new(AbpClaimTypes.UserId, Guid.NewGuid().ToString()),
            new(AbpClaimTypes.UserName, $"op-{Guid.NewGuid():N}"[..16])
        };
        claims.AddRange(roleNames.Select(r => new Claim(AbpClaimTypes.Role, r)));

        return _principalAccessor.Change(new ClaimsPrincipal(new ClaimsIdentity(claims, "Testing")));
    }

    [Fact]
    public async Task A_role_keeps_both_scopes_and_legacy_reads_only_see_business()
    {
        var role = await EnsureRoleAsync($"dual-{Guid.NewGuid():N}");
        using var principal = AsOperator("admin");
        var business = await _appService.CreateAsync(new() { RoleName = role, ScopeType = DataScopeTypeEnum.All });
        var missing = await Should.ThrowAsync<BusinessException>(() =>
            _appService.GetByRoleNameAsync(role, DataScopePurposeEnum.Employees));
        missing.Code.ShouldBe(ClientErrorCodes.NotFound);

        var employee = await _appService.CreateAsync(new()
        {
            RoleName = role.ToUpperInvariant(), Purpose = DataScopePurposeEnum.Employees, ScopeType = DataScopeTypeEnum.SelfOnly
        });
        employee.Purpose.ShouldBe(DataScopePurposeEnum.Employees);
        (await _appService.GetByRoleNameAsync(role)).Id.ShouldBe(business.Id);
        (await _appService.GetByRoleNameAsync(role, DataScopePurposeEnum.Employees)).Id.ShouldBe(employee.Id);
        (await _appService.GetAsync(employee.Id)).Purpose.ShouldBe(DataScopePurposeEnum.Employees);
        var list = await _appService.GetListAsync(new PagedAndSortedResultRequestDto { MaxResultCount = 100 });
        list.Items.Where(x => x.RoleName == role).Single().Id.ShouldBe(business.Id);
        list.Items.ShouldAllBe(x => x.Purpose == DataScopePurposeEnum.Business);

        await Should.ThrowAsync<AbpValidationException>(() =>
            _appService.UpdateAsync(employee.Id, new() { RoleName = role, ScopeType = DataScopeTypeEnum.All }));
        await _appService.DeleteAsync(employee.Id);
        (await _appService.GetByRoleNameAsync(role)).ScopeType.ShouldBe(DataScopeTypeEnum.All);
        (await Should.ThrowAsync<BusinessException>(() =>
            _appService.GetByRoleNameAsync(role, DataScopePurposeEnum.Employees))).Code.ShouldBe(ClientErrorCodes.NotFound);
    }

    [Fact]
    public async Task Business_All_cannot_create_override_or_remove_an_unrelated_employee_scope()
    {
        var finance = await EnsureRoleAsync($"finance-{Guid.NewGuid():N}");
        var target = await EnsureRoleAsync($"target-{Guid.NewGuid():N}");
        var employee = new RoleDataScope(Guid.NewGuid(), target, DataScopeTypeEnum.All, purpose: DataScopePurposeEnum.Employees);
        await WithUnitOfWorkAsync(async () =>
        {
            await _scopeRepository.InsertAsync(new RoleDataScope(Guid.NewGuid(), finance, DataScopeTypeEnum.All));
            await _scopeRepository.InsertAsync(employee);
        });
        using var principal = AsOperator(finance);
        var create = await Should.ThrowAsync<BusinessException>(() => _appService.CreateAsync(new()
        {
            RoleName = finance, Purpose = DataScopePurposeEnum.Employees, ScopeType = DataScopeTypeEnum.All
        }));
        var update = await Should.ThrowAsync<BusinessException>(() => _appService.UpdateAsync(employee.Id, new()
        {
            RoleName = target, Purpose = DataScopePurposeEnum.Employees, ScopeType = DataScopeTypeEnum.SelfOnly
        }));
        var delete = await Should.ThrowAsync<BusinessException>(() => _appService.DeleteAsync(employee.Id));
        foreach (var error in new[] { create, update, delete })
            error.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation);
        (await _appService.GetAsync(employee.Id)).ScopeType.ShouldBe(DataScopeTypeEnum.All);
    }

    [Fact]
    public async Task Invalid_purpose_and_scope_types_do_not_create_a_configuration()
    {
        Should.Throw<System.Text.Json.JsonException>(() =>
            System.Text.Json.JsonSerializer.Deserialize<CreateUpdateRoleDataScopeDto>("""{"RoleName":"reader","Purpose":1}"""));
        var role = await EnsureRoleAsync($"invalid-{Guid.NewGuid():N}");
        using var principal = AsOperator("admin");
        await Should.ThrowAsync<AbpValidationException>(() => _appService.GetByRoleNameAsync(role, (DataScopePurposeEnum)99));
        await Should.ThrowAsync<AbpValidationException>(() => _appService.CreateAsync(new()
        {
            RoleName = role, Purpose = (DataScopePurposeEnum)99, ScopeType = DataScopeTypeEnum.All
        }));
        await Should.ThrowAsync<AbpValidationException>(() => _appService.CreateAsync(new()
        {
            RoleName = role, ScopeType = (DataScopeTypeEnum)99
        }));
        await Should.ThrowAsync<AbpValidationException>(() => _appService.CreateAsync(new()
        {
            RoleName = role, ScopeType = DataScopeTypeEnum.Custom
        }));
        (await WithUnitOfWorkAsync(() => _scopeRepository.CountAsync(scope => scope.RoleName == role))).ShouldBe(0);
    }

    [Theory]
    [InlineData(DataScopePurposeEnum.Business)]
    [InlineData(DataScopePurposeEnum.Employees)]
    public async Task Admin_cannot_be_restricted(DataScopePurposeEnum purpose)
    {
        using var principal = AsOperator("admin");
        var exception = await Should.ThrowAsync<BusinessException>(() => _appService.CreateAsync(new()
        {
            RoleName = "Admin", Purpose = purpose, ScopeType = DataScopeTypeEnum.SelfOnly
        }));
        exception.Code.ShouldBe(ClientErrorCodes.Forbidden);
    }

    [Fact]
    public async Task Rename_and_delete_follow_both_scopes()
    {
        var roles = GetRequiredService<IIdentityRoleAppService>();
        var name = await EnsureRoleAsync($"old-{Guid.NewGuid():N}");
        var role = await _roleRepository.FindByNormalizedNameAsync(name.ToUpperInvariant());
        role.ShouldNotBeNull();
        await WithUnitOfWorkAsync(async () =>
        {
            await _scopeRepository.InsertAsync(new RoleDataScope(Guid.NewGuid(), name, DataScopeTypeEnum.All));
            await _scopeRepository.InsertAsync(new RoleDataScope(Guid.NewGuid(), name, DataScopeTypeEnum.SelfOnly,
                purpose: DataScopePurposeEnum.Employees));
        });
        var renamed = $"new-{Guid.NewGuid():N}";
        await roles.UpdateAsync(role.Id, new() { Name = renamed, ConcurrencyStamp = role.ConcurrencyStamp });
        (await _appService.GetByRoleNameAsync(renamed)).ScopeType.ShouldBe(DataScopeTypeEnum.All);
        (await _appService.GetByRoleNameAsync(renamed, DataScopePurposeEnum.Employees)).ScopeType.ShouldBe(DataScopeTypeEnum.SelfOnly);
        using (var work = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true))
        {
            await roles.DeleteAsync(role.Id);
            await work.CompleteAsync();
        }
        (await WithUnitOfWorkAsync(() => _scopeRepository.CountAsync(x => x.RoleName == name || x.RoleName == renamed)))
            .ShouldBe(0);
    }

    [Fact]
    public async Task GetByRoleNameAsync_Should_Project_Unconfigured_Role_As_NotFound()
    {
        var roleName = await EnsureRoleAsync($"ds-unconfigured-{Guid.NewGuid():N}");

        using (AsOperator("admin"))
        {
            var exception = await Should.ThrowAsync<Exception>(() =>
                _appService.GetByRoleNameAsync(roleName));

            var projector = new ClientErrorHttpProjector(
                GetRequiredService<IClientErrorProjectionCore>(),
                new AdminErrorEligibilityResolver());
            var projection = await projector.ProjectAsync(new ClientErrorHttpProjectionContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = ServiceProvider },
                Exception = exception,
            });

            projection.ShouldNotBeNull();
            projection.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
            projection.Body.PublicCode.ShouldBe(ClientErrorCodes.NotFound);
            exception.ShouldBeOfType<BusinessException>().Code.ShouldBe(ClientErrorCodes.NotFound);

            await WithUnitOfWorkAsync(async () =>
                (await _scopeRepository.CountAsync(x => x.RoleName == roleName)).ShouldBe(0));
        }
    }

    [Fact]
    public async Task GetByRoleNameAsync_Should_Return_Configured_Scope_And_Custom_OrganizationUnits()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = await EnsureRoleAsync($"ds-read-{suffix}");
        var ouA = new OrganizationUnit(Guid.NewGuid(), $"OU-read-A-{suffix}");
        var ouB = new OrganizationUnit(Guid.NewGuid(), $"OU-read-B-{suffix}");
        var scope = CreateCustomScope(roleName, ouA.Id, ouB.Id);
        await WithUnitOfWorkAsync(async () =>
        {
            await _ouManager.CreateAsync(ouA);
            await _ouManager.CreateAsync(ouB);
            await _scopeRepository.InsertAsync(scope, autoSave: true);
        });

        using (AsOperator("admin"))
        {
            var result = await _appService.GetByRoleNameAsync(roleName);

            result.Id.ShouldBe(scope.Id);
            result.RoleName.ShouldBe(roleName);
            result.ScopeType.ShouldBe(DataScopeTypeEnum.Custom);
            result.CustomOrganizationUnitIds.OrderBy(id => id)
                .ShouldBe(new[] { ouA.Id, ouB.Id }.OrderBy(id => id));
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Store_Canonical_RoleName()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = await EnsureRoleAsync($"Ds-Canonical-{suffix}");

        using (AsOperator("admin"))
        {
            var created = await _appService.CreateAsync(new CreateUpdateRoleDataScopeDto
            {
                RoleName = roleName.ToUpperInvariant(),
                ScopeType = DataScopeTypeEnum.All
            });

            created.RoleName.ShouldBe(roleName);
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_Mixed_Case_Duplicate_With_Canonical_Name()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = await EnsureRoleAsync($"ds-dup-{suffix}");

        using (AsOperator("admin"))
        {
            await _appService.CreateAsync(new CreateUpdateRoleDataScopeDto
            {
                RoleName = roleName,
                ScopeType = DataScopeTypeEnum.All
            });

            var ex = await Should.ThrowAsync<BusinessException>(() => _appService.CreateAsync(
                new CreateUpdateRoleDataScopeDto
                {
                    RoleName = roleName.ToUpperInvariant(),
                    ScopeType = DataScopeTypeEnum.SelfOnly
                }));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeAlreadyExists);
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_All_When_Operator_NotAll()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = await EnsureRoleAsync($"ds-esc-target-{suffix}");

        using (AsOperator($"ds-esc-op-{suffix}"))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => _appService.CreateAsync(
                new CreateUpdateRoleDataScopeDto
                {
                    RoleName = roleName,
                    ScopeType = DataScopeTypeEnum.All
                }));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation);
        }
    }

    [Theory]
    [InlineData(DataScopeTypeEnum.CurrentOu)]
    [InlineData(DataScopeTypeEnum.CurrentOuAndChildren)]
    public async Task CreateAsync_Should_Reject_OuDerived_Scopes_When_Operator_NotAll(DataScopeTypeEnum scopeType)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = await EnsureRoleAsync($"ds-esc-ou-{suffix}");

        using (AsOperator($"ds-esc-ou-op-{suffix}"))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => _appService.CreateAsync(
                new CreateUpdateRoleDataScopeDto
                {
                    RoleName = roleName,
                    ScopeType = scopeType
                }));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation);
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Allow_All_When_Operator_IsAdmin()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = await EnsureRoleAsync($"ds-admin-target-{suffix}");

        using (AsOperator("admin"))
        {
            var created = await _appService.CreateAsync(new CreateUpdateRoleDataScopeDto
            {
                RoleName = roleName,
                ScopeType = DataScopeTypeEnum.All
            });

            created.ScopeType.ShouldBe(DataScopeTypeEnum.All);
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_CustomOu_Outside_Operator_Scope()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var operatorRoleName = await EnsureRoleAsync($"ds-cu-op-{suffix}");
        var targetRoleName = await EnsureRoleAsync($"ds-cu-target-{suffix}");

        var ouA = new OrganizationUnit(Guid.NewGuid(), $"OU-A-{suffix}");
        var ouB = new OrganizationUnit(Guid.NewGuid(), $"OU-B-{suffix}");
        await WithUnitOfWorkAsync(async () =>
        {
            await _ouManager.CreateAsync(ouA);
            await _ouManager.CreateAsync(ouB);
            await _scopeRepository.InsertAsync(CreateCustomScope(operatorRoleName, ouA.Id), autoSave: true);
        });

        using (AsOperator(operatorRoleName))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => _appService.CreateAsync(
                new CreateUpdateRoleDataScopeDto
                {
                    RoleName = targetRoleName,
                    ScopeType = DataScopeTypeEnum.Custom,
                    CustomOrganizationUnitIds = new List<Guid> { ouA.Id, ouB.Id }
                }));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeCustomOuOutOfScope);
            ex.Data["Count"]!.ToString().ShouldBe("1");
        }
    }

    [Fact]
    public async Task CreateAsync_Should_Allow_CustomOu_Within_Operator_Scope()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var operatorRoleName = await EnsureRoleAsync($"ds-cu-ok-op-{suffix}");
        var targetRoleName = await EnsureRoleAsync($"ds-cu-ok-target-{suffix}");

        var ouA = new OrganizationUnit(Guid.NewGuid(), $"OU-A-{suffix}");
        await WithUnitOfWorkAsync(async () =>
        {
            await _ouManager.CreateAsync(ouA);
            await _scopeRepository.InsertAsync(CreateCustomScope(operatorRoleName, ouA.Id), autoSave: true);
        });

        using (AsOperator(operatorRoleName))
        {
            var created = await _appService.CreateAsync(new CreateUpdateRoleDataScopeDto
            {
                RoleName = targetRoleName,
                ScopeType = DataScopeTypeEnum.Custom,
                CustomOrganizationUnitIds = new List<Guid> { ouA.Id }
            });

            created.CustomOrganizationUnitIds.ShouldContain(ouA.Id);
        }
    }

    [Fact]
    public async Task UpdateAsync_Should_Reject_Escalation_To_All()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var roleName = await EnsureRoleAsync($"ds-esc-upd-{suffix}");

        var entityId = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => _scopeRepository.InsertAsync(
            new RoleDataScope(entityId, roleName, DataScopeTypeEnum.SelfOnly), autoSave: true));

        using (AsOperator($"ds-esc-upd-op-{suffix}"))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => _appService.UpdateAsync(
                entityId,
                new CreateUpdateRoleDataScopeDto
                {
                    RoleName = roleName,
                    ScopeType = DataScopeTypeEnum.All
                }));
            ex.Code.ShouldBe(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeEscalation);
        }
    }
}
