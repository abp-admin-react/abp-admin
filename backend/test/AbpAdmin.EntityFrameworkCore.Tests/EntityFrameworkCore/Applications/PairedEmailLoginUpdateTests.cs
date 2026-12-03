using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Shouldly;
using Volo.Abp.Account;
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_paired_update_in_a_nontransactional_unit_leaves_no_changes(bool updateOwnProfile)
    {
        const string originalLogin = "paired-email-login";
        const string originalEmail = "old@example.test";
        const string newEmail = "new@example.test";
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
                    UserName = newEmail,
                    Email = newEmail,
                    Name = name,
                    ConcurrencyStamp = original.ConcurrencyStamp
                });
            }

            return users.UpdateAsync(original.Id, new IdentityUserUpdateDto
            {
                UserName = newEmail,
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
            user.UserName.ShouldBe(newEmail);
            user.Email.ShouldBe(newEmail);
            user.EmailConfirmed.ShouldBeFalse();
            user.Name.ShouldBe("Valid name");
        });
    }
}
