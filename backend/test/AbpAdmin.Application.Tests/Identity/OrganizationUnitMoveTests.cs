using System;
using System.Threading.Tasks;
using AbpAdmin.Localization;
using Microsoft.Extensions.Localization;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.Identity;

public abstract class OrganizationUnitMoveTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IOrganizationUnitAppService _ouAppService;
    private readonly IOrganizationUnitRepository _ouRepository;
    private readonly OrganizationUnitManager _ouManager;
    private readonly IStringLocalizer<AbpAdminResource> _localizer;

    protected OrganizationUnitMoveTests()
    {
        _ouAppService = GetRequiredService<IOrganizationUnitAppService>();
        _ouRepository = GetRequiredService<IOrganizationUnitRepository>();
        _ouManager = GetRequiredService<OrganizationUnitManager>();
        _localizer = GetRequiredService<IStringLocalizer<AbpAdminResource>>();
    }

    private async Task<OrganizationUnit> CreateOuAsync(string displayName, Guid? parentId)
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName, parentId);
        await WithUnitOfWorkAsync(async () => { await _ouManager.CreateAsync(ou); });
        return ou;
    }

    private async Task DeleteOuAsync(Guid id)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            if (await _ouRepository.FindAsync(id) != null)
            {
                await _ouManager.DeleteAsync(id);
            }
        });
    }

    [Fact]
    public async Task MoveAsync_Should_Reject_Move_Into_Own_Subtree()
    {
        var root = await CreateOuAsync($"移动根A-{Guid.NewGuid().ToString("N")[..6]}", null);
        var child = await CreateOuAsync($"移动子B-{Guid.NewGuid().ToString("N")[..6]}", root.Id);
        var grandchild = await CreateOuAsync($"移动孙C-{Guid.NewGuid().ToString("N")[..6]}", child.Id);

        try
        {
            var exception = await Should.ThrowAsync<UserFriendlyException>(async () =>
                await _ouAppService.MoveAsync(root.Id, new MoveOrganizationUnitInput { ParentId = grandchild.Id }));

            exception.Message.ShouldBe(
                _localizer["OrganizationUnit:CannotMoveIntoOwnSubtree", root.DisplayName].Value);

            await Should.ThrowAsync<UserFriendlyException>(async () =>
                await _ouAppService.MoveAsync(child.Id, new MoveOrganizationUnitInput { ParentId = child.Id }));

            (await _ouRepository.GetAsync(root.Id)).ParentId.ShouldBeNull();
            var childAfter = await _ouRepository.GetAsync(child.Id);
            childAfter.ParentId.ShouldBe(root.Id);
            childAfter.Code.ShouldStartWith((await _ouRepository.GetAsync(root.Id)).Code + ".");
        }
        finally
        {
            await DeleteOuAsync(grandchild.Id);
            await DeleteOuAsync(child.Id);
            await DeleteOuAsync(root.Id);
        }
    }

    [Fact]
    public async Task MoveAsync_Should_Move_To_Root_When_ParentId_Null()
    {
        var root = await CreateOuAsync($"移动根R-{Guid.NewGuid().ToString("N")[..6]}", null);
        var child = await CreateOuAsync($"移动子C-{Guid.NewGuid().ToString("N")[..6]}", root.Id);
        var grandchild = await CreateOuAsync($"移动孙G-{Guid.NewGuid().ToString("N")[..6]}", child.Id);

        try
        {
            await _ouAppService.MoveAsync(child.Id, new MoveOrganizationUnitInput { ParentId = null });

            var moved = await _ouRepository.GetAsync(child.Id);
            moved.ParentId.ShouldBeNull();
            moved.Code.Length.ShouldBe(5);
            moved.Code.ShouldNotStartWith((await _ouRepository.GetAsync(root.Id)).Code);

            var grandchildAfter = await _ouRepository.GetAsync(grandchild.Id);
            grandchildAfter.Code.ShouldStartWith(moved.Code + ".");
        }
        finally
        {
            await DeleteOuAsync(grandchild.Id);
            await DeleteOuAsync(child.Id);
            await DeleteOuAsync(root.Id);
        }
    }

    [Fact]
    public async Task MoveAsync_Should_Reparent_Code_Prefix_When_Moved_Under_Another_Tree()
    {
        var rootA = await CreateOuAsync($"移动树A-{Guid.NewGuid().ToString("N")[..6]}", null);
        var childA = await CreateOuAsync($"A子-{Guid.NewGuid().ToString("N")[..6]}", rootA.Id);
        var grandchildA = await CreateOuAsync($"A孙-{Guid.NewGuid().ToString("N")[..6]}", childA.Id);
        var rootB = await CreateOuAsync($"移动树B-{Guid.NewGuid().ToString("N")[..6]}", null);

        try
        {
            await _ouAppService.MoveAsync(childA.Id, new MoveOrganizationUnitInput { ParentId = rootB.Id });

            var moved = await _ouRepository.GetAsync(childA.Id);
            moved.ParentId.ShouldBe(rootB.Id);
            var newParentCode = (await _ouRepository.GetAsync(rootB.Id)).Code;
            moved.Code.ShouldStartWith(newParentCode + ".");

            (await _ouRepository.GetAsync(grandchildA.Id)).Code
                .ShouldStartWith(moved.Code + ".");
        }
        finally
        {
            await DeleteOuAsync(grandchildA.Id);
            await DeleteOuAsync(childA.Id);
            await DeleteOuAsync(rootA.Id);
            await DeleteOuAsync(rootB.Id);
        }
    }
}
