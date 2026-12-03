using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Identity;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class UserNicknameTests : AbpAdminEntityFrameworkCoreTestBase
{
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
        using var principal = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(AbpClaimTypes.UserId, first.Id.ToString())], "test")));
        var profile = GetRequiredService<IProfileAppService>();
        var before = await WithUnitOfWorkAsync(() => profile.GetAsync());
        before.GetProperty<string>(UserNickname.PropertyName).ShouldBe("业务同事");
        var editProfile = new UpdateProfileDto { UserName = first.UserName, Email = first.Email, ConcurrencyStamp = before.ConcurrencyStamp };
        var saved = await WithUnitOfWorkAsync(() => profile.UpdateAsync(editProfile));
        saved.GetProperty<string>(UserNickname.PropertyName).ShouldBe("业务同事");
        editProfile.ConcurrencyStamp = saved.ConcurrencyStamp;
        editProfile.SetProperty(UserNickname.PropertyName, "新的显示昵称");
        await WithUnitOfWorkAsync(() => profile.UpdateAsync(editProfile));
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
        // Old releases accepted an unrelated email as a login name. Recreate only the persisted legacy values.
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
