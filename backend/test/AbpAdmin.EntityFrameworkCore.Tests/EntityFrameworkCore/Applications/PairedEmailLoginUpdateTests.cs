using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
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
public class PairedEmailLoginUpdateTests : AbpAdminEntityFrameworkCoreTestBase
{
    protected override void AfterAddApplication(IServiceCollection services)
    {
        base.AfterAddApplication(services);
        // The shared EF test module forces every unit of work to be nontransactional.
        services.Replace(ServiceDescriptor.Singleton<IUnitOfWorkManager>(provider =>
            provider.GetRequiredService<UnitOfWorkManager>()));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task A_failed_update_in_a_nontransactional_unit_leaves_no_changes(bool updateOwnProfile, bool useEmailLogin)
    {
        const string originalLogin = "paired-email-login";
        const string originalEmail = "old@example.test";
        const string newEmail = "new@example.test";
        var newLogin = useEmailLogin ? newEmail : "new-login";
        var users = GetRequiredService<IIdentityUserAppService>();
        var original = await WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true }, async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            db.Database.CurrentTransaction.ShouldNotBeNull();
            var created = await users.CreateAsync(new IdentityUserCreateDto
            {
                UserName = originalLogin,
                Email = originalEmail,
                Password = "Secure!12345",
                IsActive = true
            });
            var manager = GetRequiredService<IdentityUserManager>();
            var user = await manager.GetByIdAsync(created.Id);
            user.SetEmailConfirmed(true);
            (await manager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
            return new { user.Id, user.SecurityStamp, user.ConcurrencyStamp };
        });

        using var currentUser = updateOwnProfile
            ? GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, original.Id.ToString())], "test")))
            : null;

        Task SaveAsync(string name)
        {
            if (updateOwnProfile)
            {
                return GetRequiredService<IProfileAppService>().UpdateAsync(new UpdateProfileDto
                {
                    UserName = newLogin,
                    Email = newEmail,
                    Name = name,
                    ConcurrencyStamp = original.ConcurrencyStamp
                });
            }

            return users.UpdateAsync(original.Id, new IdentityUserUpdateDto
            {
                UserName = newLogin,
                Email = newEmail,
                Name = name,
                ConcurrencyStamp = original.ConcurrencyStamp,
                IsActive = true
            });
        }

        var options = new AbpUnitOfWorkOptions { IsTransactional = false };
        var failure = await Should.ThrowAsync<DbUpdateException>(() =>
            // PostgreSQL rejects NUL in the name column after Identity persists the earlier property changes.
            WithUnitOfWorkAsync(options, () => SaveAsync("invalid\0name")));
        failure.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.CharacterNotInRepertoire);

        await WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            var user = await db.Users.AsNoTracking().SingleAsync(user => user.Id == original.Id);
            user.UserName.ShouldBe(originalLogin);
            user.Email.ShouldBe(originalEmail);
            user.SecurityStamp.ShouldBe(original.SecurityStamp);
            user.ConcurrencyStamp.ShouldBe(original.ConcurrencyStamp);
            user.EmailConfirmed.ShouldBeTrue();
        });

        await WithUnitOfWorkAsync(options, () => SaveAsync("Valid name"));

        await WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            var user = await db.Users.AsNoTracking().SingleAsync(user => user.Id == original.Id);
            user.UserName.ShouldBe(newLogin);
            user.Email.ShouldBe(newEmail);
            user.EmailConfirmed.ShouldBeFalse();
            user.Name.ShouldBe("Valid name");
        });
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Invalid_nickname_does_not_commit_a_rename_from_a_legacy_email_alias(bool updateOwnProfile, bool useEmailLogin)
    {
        const string legacyLogin = "legacy-login@example.test";
        const string originalEmail = "old-verified@example.test";
        const string newEmail = "new-verified@example.test";
        var users = GetRequiredService<IIdentityUserAppService>();
        var original = await WithUnitOfWorkAsync(async () =>
        {
            var created = await users.CreateAsync(new IdentityUserCreateDto
            {
                UserName = "legacy-login",
                Email = originalEmail,
                Password = "Secure!12345",
                IsActive = true
            });

            // Recreate a persisted login alias accepted before new email-shaped logins had to match their mailbox.
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            await db.Users.Where(user => user.Id == created.Id).ExecuteUpdateAsync(update => update
                .SetProperty(user => user.UserName, legacyLogin)
                .SetProperty(user => user.NormalizedUserName, legacyLogin.ToUpperInvariant())
                .SetProperty(user => user.EmailConfirmed, true));
            return await db.Users.AsNoTracking().SingleAsync(user => user.Id == created.Id);
        });

        using var currentUser = updateOwnProfile
            ? GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, original.Id.ToString())], "test")))
            : null;

        var newLogin = useEmailLogin ? newEmail : "new-login";
        async Task UpdateAsync()
        {
            if (updateOwnProfile)
            {
                var profile = new UpdateProfileDto
                {
                    UserName = newLogin, Email = newEmail, ConcurrencyStamp = original.ConcurrencyStamp
                };
                profile.SetProperty(UserNickname.PropertyName, newEmail);
                await GetRequiredService<IProfileAppService>().UpdateAsync(profile);
                return;
            }

            var input = new IdentityUserUpdateDto
            {
                UserName = newLogin, Email = newEmail, ConcurrencyStamp = original.ConcurrencyStamp, IsActive = true
            };
            input.SetProperty(UserNickname.PropertyName, newEmail);
            await users.UpdateAsync(original.Id, input);
        }

        var failure = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(
            new AbpUnitOfWorkOptions { IsTransactional = false }, UpdateAsync));
        failure.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.InvalidNickname);

        await WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            var user = await db.Users.AsNoTracking().SingleAsync(user => user.Id == original.Id);
            user.UserName.ShouldBe(legacyLogin);
            user.Email.ShouldBe(originalEmail);
            user.EmailConfirmed.ShouldBeTrue();
            user.SecurityStamp.ShouldBe(original.SecurityStamp);
            user.ConcurrencyStamp.ShouldBe(original.ConcurrencyStamp);
        });
    }
}
