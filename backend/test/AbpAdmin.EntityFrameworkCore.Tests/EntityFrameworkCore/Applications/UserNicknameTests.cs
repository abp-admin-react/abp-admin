using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.DataScopes;
using AbpAdmin.Identity;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class UserNicknameTests : AbpAdminEntityFrameworkCoreTestBase
{
    [Fact]
    public async Task Business_lists_only_resolve_visible_users_in_the_current_tenant()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        var created = await WithUnitOfWorkAsync(() => users.CreateAsync(Input("可见员工", "batch@example.test")));
        var tenant = GetRequiredService<ICurrentTenant>();
        var permissions = Substitute.For<IPermissionChecker>();
        var grants = new MultiplePermissionGrantResult();
        permissions.IsGrantedAsync(Arg.Any<string[]>()).Returns(grants);
        var directory = new EfCoreAdminGridProjections(GetRequiredService<IDbContextProvider<AbpAdminDbContext>>(),
            new EmployeeDirectory(GetRequiredService<IRepository<IdentityUser, Guid>>(), tenant,
                permissions, GetRequiredService<ICurrentDataScopeProvider>()));
        Guid?[] ids = [created.Id, created.Id, null, Guid.NewGuid()];
        (await WithUnitOfWorkAsync(() => directory.UserDisplayNamesAsync(ids))).ShouldBeEmpty();
        grants.Result[IdentityPermissions.Users.Default] = PermissionGrantResult.Granted;
        var found = await WithUnitOfWorkAsync(() => directory.UserDisplayNamesAsync(ids));
        found.Count.ShouldBe(1);
        found[created.Id].ShouldBe("可见员工");
        using (tenant.Change(Guid.NewGuid()))
        {
            (await WithUnitOfWorkAsync(() => directory.UserDisplayNamesAsync(ids))).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Sessions_search_by_nickname_but_keep_the_distinct_user_ids_and_unmatched_sessions()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        var manager = GetRequiredService<IdentitySessionManager>();
        var sessions = GetRequiredService<IIdentitySessionAppService>();
        var first = await WithUnitOfWorkAsync(() => users.CreateAsync(Input("同名员工", "session1@example.test")));
        var second = await WithUnitOfWorkAsync(() => users.CreateAsync(Input("同名员工", "session2@example.test")));
        var missing = Guid.NewGuid();
        foreach (var id in new[] { first.Id, second.Id, missing })
        {
            await WithUnitOfWorkAsync(() => manager.CreateAsync(id, Guid.NewGuid().ToString("N"),
                "Web", null, "AbpAdmin_App", "127.0.0.1"));
        }

        var found = await sessions.QueryAsync(new GridQueryInput
        {
            Keyword = "同名", Sort = [new() { Field = "userDisplayName" }]
        });
        found.TotalCount.ShouldBe(2);
        found.Items.Select(x => x.UserId).ShouldBe([first.Id, second.Id], ignoreOrder: true);
        found.Items.ShouldAllBe(x => x.UserDisplayName == "同名员工" && x.IpRegion == "内网IP");
        var byId = await sessions.QueryAsync(new GridQueryInput
        {
            Filters = [new() { Field = "userId", Conditions = [new() { Op = "eq", Value = first.Id.ToString() }] }]
        });
        byId.Items.Single().UserId.ShouldBe(first.Id);
        var orphan = await sessions.QueryAsync(new GridQueryInput { Keyword = missing.ToString() });
        orphan.Items.Single().UserDisplayName.ShouldBeNull();
        var legacy = await sessions.GetListAsync(new GetIdentitySessionListInput { UserId = second.Id });
        legacy.Items.Single().UserDisplayName.ShouldBe("同名员工");
    }

    [Fact]
    public async Task Session_display_names_fall_back_to_non_email_logins_only_in_the_same_tenant()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        var manager = GetRequiredService<IdentitySessionManager>();
        var sessions = GetRequiredService<IIdentitySessionAppService>();
        foreach (var login in new[] { "team-lead", "private@example.test" })
        {
            var created = await WithUnitOfWorkAsync(() => users.CreateAsync(new IdentityUserCreateDto
            {
                UserName = login, Email = login.Contains('@') ? login : "lead@example.test",
                Password = "Secret!1234", IsActive = true
            }));
            async Task<IdentitySessionDto> CreateAndReadAsync()
            {
                var id = Guid.NewGuid().ToString("N");
                await WithUnitOfWorkAsync(() => manager.CreateAsync(created.Id, id, "Web", null, "AbpAdmin_App", null));
                return (await sessions.QueryAsync(new GridQueryInput { Keyword = id })).Items.Single();
            }
            var own = await CreateAndReadAsync();
            own.UserDisplayName.ShouldBe(login.Contains('@') ? null : login);
            (await sessions.QueryAsync(new GridQueryInput { Keyword = login })).TotalCount
                .ShouldBe(login.Contains('@') ? 0 : 1);
            using (GetRequiredService<Volo.Abp.MultiTenancy.ICurrentTenant>().Change(Guid.NewGuid()))
            {
                (await CreateAndReadAsync()).UserDisplayName.ShouldBeNull();
            }
        }
    }

    [Fact]
    public async Task Same_nickname_keeps_two_login_identities_and_is_searchable_and_editable()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        var first = await WithUnitOfWorkAsync(() => users.CreateAsync(Input("  业务同事  ", "one@example.test")));
        var second = await WithUnitOfWorkAsync(() => users.CreateAsync(Input("业务同事", "two@example.test")));
        first.UserName.ShouldNotBe(second.UserName);
        first.UserName.ShouldNotContain("@");
        first.GetProperty<string>(UserNickname.PropertyName).ShouldBe("业务同事");
        var grid = GetRequiredService<IIdentityUserSearchAppService>();
        var matches = await WithUnitOfWorkAsync(() => grid.QueryAsync(new GridQueryInput { Keyword = "业务同事" }));
        matches.TotalCount.ShouldBe(2);
        matches.Items.ShouldAllBe(r => r.Nickname == "业务同事");

        var update = new IdentityUserUpdateDto
        {
            UserName = first.UserName, Email = first.Email, IsActive = true, ConcurrencyStamp = first.ConcurrencyStamp
        };
        var unchanged = await WithUnitOfWorkAsync(() => users.UpdateAsync(first.Id, update));
        unchanged.GetProperty<string>(UserNickname.PropertyName).ShouldBe("业务同事");
        using (GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(AbpClaimTypes.UserId, first.Id.ToString())], "test"))))
        {
            var profile = GetRequiredService<IProfileAppService>();
            var before = await WithUnitOfWorkAsync(() => profile.GetAsync());
            before.GetProperty<string>(UserNickname.PropertyName).ShouldBe("业务同事");
            var editProfile = new UpdateProfileDto { UserName = first.UserName, Email = first.Email, ConcurrencyStamp = before.ConcurrencyStamp };
            var saved = await WithUnitOfWorkAsync(() => profile.UpdateAsync(editProfile));
            saved.GetProperty<string>(UserNickname.PropertyName).ShouldBe("业务同事");
            editProfile.ConcurrencyStamp = saved.ConcurrencyStamp;
            editProfile.SetProperty(UserNickname.PropertyName, "新的显示昵称");
            await WithUnitOfWorkAsync(() => profile.UpdateAsync(editProfile));
            var self = await WithUnitOfWorkAsync(() => profile.GetAsync());
            self.GetProperty<string>(UserNickname.PropertyName).ShouldBe("新的显示昵称");
            await Should.ThrowAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
                WithUnitOfWorkAsync(() => users.GetAsync(first.Id)));
        }
        var after = await WithUnitOfWorkAsync(() => users.GetAsync(first.Id));
        after.UserName.ShouldBe(first.UserName);
        after.GetProperty<string>(UserNickname.PropertyName).ShouldBe("新的显示昵称");
    }

    [Fact]
    public async Task Email_shaped_nicknames_and_duplicate_emails_project_all_offending_fields()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        const string taken = "inuse@example.test";
        await WithUnitOfWorkAsync(() => users.CreateAsync(Input("成员", taken)));
        foreach (var test in new[]
        {
            (taken, taken, AbpAdminDomainErrorCodes.Identity.InvalidNicknameAndDuplicateEmail),
            ("other@example.test", "new@example.test", AbpAdminDomainErrorCodes.Identity.InvalidNickname),
            ("new@example.test", "new@example.test", AbpAdminDomainErrorCodes.Identity.InvalidNickname),
            ("  ", "blank@example.test", AbpAdminDomainErrorCodes.Identity.InvalidNickname),
            (new string('x', UserNickname.MaxLength + 1), "long@example.test", AbpAdminDomainErrorCodes.Identity.InvalidNickname),
            ("成员", taken.ToUpperInvariant(), AbpAdminDomainErrorCodes.Identity.DuplicateEmail)
        })
        {
            var error = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
                users.CreateAsync(Input(test.Item1, test.Item2))));
            error.Code.ShouldBe(test.Item3);
        }
    }

    [Fact]
    public async Task A_legacy_email_alias_survives_edits_and_stays_reserved_until_renamed()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        const string alias = "legacy-alias@example.test";
        const string password = "Secret!1234";
        var original = await WithUnitOfWorkAsync(() => users.CreateAsync(new IdentityUserCreateDto
        {
            UserName = "legacy", Email = "actual@example.test", Password = password, IsActive = true
        }));
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            await db.Users.Where(u => u.Id == original.Id).ExecuteUpdateAsync(updates => updates
                .SetProperty(u => u.UserName, alias).SetProperty(u => u.NormalizedUserName, alias.ToUpperInvariant()));
        });
        var error = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
            users.CreateAsync(Input("成员", alias.ToUpperInvariant()))));
        error.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.DuplicateEmail);
        var updated = await WithUnitOfWorkAsync(() => users.UpdateAsync(original.Id, new IdentityUserUpdateDto
        {
            UserName = alias, Email = "changed@example.test", IsActive = true, ConcurrencyStamp = original.ConcurrencyStamp,
        }));
        updated.UserName.ShouldBe(alias);
        await WithUnitOfWorkAsync(async () =>
        {
            var manager = GetRequiredService<IdentityUserManager>();
            var account = (await manager.FindByNameAsync(alias)).ShouldNotBeNull();
            account.Id.ShouldBe(original.Id);
            (await manager.CheckPasswordAsync(account, password)).ShouldBeTrue();
        });
        await WithUnitOfWorkAsync(() => users.UpdateAsync(original.Id, new IdentityUserUpdateDto
        {
            UserName = "legacy-renamed", Email = updated.Email, IsActive = true, ConcurrencyStamp = updated.ConcurrencyStamp,
        }));
        (await WithUnitOfWorkAsync(() => users.CreateAsync(Input("成员", alias)))).Email.ShouldBe(alias);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Newly_assigned_email_login_names_must_match_the_accounts_own_email(bool transactional)
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        const string alias = "alias@example.test";
        var invalid = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => users.CreateAsync(new IdentityUserCreateDto
        {
            UserName = alias, Email = "other@example.test", Password = "Secret!1234", IsActive = true,
        })));
        invalid.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch);
        var owner = await WithUnitOfWorkAsync(() => users.CreateAsync(Input("成员", alias)));
        var rename = await Should.ThrowAsync<BusinessException>(async () =>
        {
            using var request = GetRequiredService<UnitOfWorkManager>()
                .Begin(new AbpUnitOfWorkOptions { IsTransactional = transactional }, requiresNew: true);
            await users.UpdateAsync(owner.Id, new IdentityUserUpdateDto
            {
                UserName = "unrelated@example.test", Email = alias, IsActive = true, ConcurrencyStamp = owner.ConcurrencyStamp,
            });
            await request.CompleteAsync();
        });
        rename.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch);
        var preserved = await WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            return await db.Users.AsNoTracking().Where(u => u.Id == owner.Id).Select(u => new { u.UserName, u.Email }).SingleAsync();
        });
        preserved.UserName.ShouldBe(owner.UserName);
        preserved.Email.ShouldBe(owner.Email);
        var matching = await WithUnitOfWorkAsync(() => users.CreateAsync(new IdentityUserCreateDto
        {
            UserName = "same@example.test", Email = "SAME@EXAMPLE.TEST", Password = "Secret!1234", IsActive = true,
        }));
        matching.UserName.ShouldBe("same@example.test");
    }

    [Fact]
    public async Task Updating_login_and_email_together_applies_the_intended_final_values()
    {
        var users = GetRequiredService<IIdentityUserAppService>();
        var owner = await WithUnitOfWorkAsync(() => users.CreateAsync(Input("成员", "initial@example.test")));
        var renamed = await WithUnitOfWorkAsync(() => users.UpdateAsync(owner.Id, new IdentityUserUpdateDto
        {
            UserName = "new@example.test", Email = "new@example.test", IsActive = true, ConcurrencyStamp = owner.ConcurrencyStamp,
        }));
        renamed.UserName.ShouldBe(renamed.Email);
        using var principal = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(AbpClaimTypes.UserId, owner.Id.ToString())], "test")));
        var profile = GetRequiredService<IProfileAppService>();
        var profileUpdate = await WithUnitOfWorkAsync(() => profile.UpdateAsync(new UpdateProfileDto
        {
            UserName = "updated@example.test", Email = "updated@example.test", ConcurrencyStamp = renamed.ConcurrencyStamp,
        }));
        profileUpdate.UserName.ShouldBe("updated@example.test");
        profileUpdate.Email.ShouldBe(profileUpdate.UserName);
    }

    private static IdentityUserCreateDto Input(string nickname, string email) => new CreateUserWithNicknameDto
    {
        Nickname = nickname, Email = email, Password = "Secret!1234", IsActive = true
    }.ToIdentityInput();
}
