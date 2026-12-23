using System;
using System.Diagnostics;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class UserEmailUniquenessTests : AbpAdminEntityFrameworkCoreTestBase
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Two_administrators_writing_the_same_email_have_one_winner(bool inTenant, bool updating)
    {
        var email = "concurrent@example.test";
        Guid? tenantId = inTenant ? Guid.NewGuid() : null;
        using var tenant = GetRequiredService<ICurrentTenant>().Change(tenantId);
        var firstPrincipal = await CreateAdministratorAsync("first-administrator");
        var secondPrincipal = await CreateAdministratorAsync("second-administrator");
        using var current = GetRequiredService<ICurrentPrincipalAccessor>().Change(firstPrincipal);
        var service = GetRequiredService<IIdentityUserAppService>();
        var units = GetRequiredService<UnitOfWorkManager>();
        IdentityUserDto? firstUser = null;
        IdentityUserDto? secondUser = null;
        if (updating)
        {
            using var seed = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
            firstUser = await CreateAsync(service, "first", "first@example.test");
            secondUser = await CreateAsync(service, "second", "second@example.test");
            await seed.CompleteAsync();
        }

        Task<IdentityUserDto> SaveAsync(IIdentityUserAppService writer, IdentityUserDto? original, string login, string address) =>
            original == null ? CreateAsync(writer, login, address) : writer.UpdateAsync(original.Id, new IdentityUserUpdateDto
            {
                UserName = login, Email = address, IsActive = true, ConcurrencyStamp = original.ConcurrencyStamp,
            });

        using var first = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
        var firstDb = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var firstPid = ((NpgsqlConnection)firstDb.Database.GetDbConnection()).ProcessID;
        var winner = await SaveAsync(service, firstUser, "first", email);
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var losingWrite = Task.Run(async () =>
        {
            using var scope = ServiceProvider.CreateScope();
            var services = scope.ServiceProvider;
            using var administrator = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(secondPrincipal);
            using var second = services.GetRequiredService<UnitOfWorkManager>()
                .Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
            var secondDb = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            started.SetResult(((NpgsqlConnection)secondDb.Database.GetDbConnection()).ProcessID);
            await SaveAsync(services.GetRequiredService<IIdentityUserAppService>(), secondUser, "second", email.ToUpperInvariant());
            await second.CompleteAsync();
        });
        try
        {
            var secondPid = await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await WaitForDatabaseLockAsync(firstPid, secondPid, losingWrite);
        }
        finally
        {
            await first.CompleteAsync();
        }
        var error = await Should.ThrowAsync<BusinessException>(() => losingWrite);
        error.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.DuplicateEmail);

        using var read = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
        var persisted = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        (await persisted.Users.SingleAsync(u => u.NormalizedEmail == email.ToUpperInvariant())).Id.ShouldBe(winner.Id);
        if (secondUser != null)
        {
            (await persisted.Users.SingleAsync(u => u.Id == secondUser.Id)).Email.ShouldBe("second@example.test");
        }
        await read.CompleteAsync();
    }

    [Fact]
    public async Task Reuse_is_allowed_across_tenants_and_after_soft_delete_but_not_for_a_disabled_account()
    {
        var service = GetRequiredService<IIdentityUserAppService>();
        var address = "independent@example.test";
        await WithUnitOfWorkAsync(() => CreateAsync(service, "host-account", address));
        var tenant = GetRequiredService<ICurrentTenant>();
        foreach (var tenantId in new[] { Guid.NewGuid(), Guid.NewGuid() })
        {
            using var change = tenant.Change(tenantId);
            using var current = GetRequiredService<ICurrentPrincipalAccessor>().Change(
                await CreateAdministratorAsync("tenant-administrator"));
            var existing = await WithUnitOfWorkAsync(() => CreateAsync(service, "disabled", address, isActive: false));
            var duplicate = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(
                () => CreateAsync(service, "new-login", address.ToUpperInvariant())));
            duplicate.Code.ShouldBe(AbpAdminDomainErrorCodes.Identity.DuplicateEmail);
            await WithUnitOfWorkAsync(() => service.DeleteAsync(existing.Id));
            var replacement = await WithUnitOfWorkAsync(() => CreateAsync(service, "new-login", address));
            replacement.Id.ShouldNotBe(existing.Id);
        }
    }

    [Fact]
    public async Task Another_unique_index_keeps_its_own_database_error()
    {
        var tenantId = Guid.NewGuid();
        using var tenant = GetRequiredService<ICurrentTenant>().Change(tenantId);
        using var write = GetRequiredService<UnitOfWorkManager>()
            .Begin(new AbpUnitOfWorkOptions { IsTransactional = true }, requiresNew: true);
        var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        db.Users.AddRange(
            new IdentityUser(Guid.NewGuid(), "existing-login", "first@example.test", tenantId),
            new IdentityUser(Guid.NewGuid(), "existing-login", "second@example.test", tenantId));
        var failure = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
        failure.InnerException.ShouldBeOfType<PostgresException>().ConstraintName.ShouldBe("UX_AbpUsers_TenantId_NormalizedUserName");
    }

    private Task<ClaimsPrincipal> CreateAdministratorAsync(string name) => WithUnitOfWorkAsync(async () =>
    {
        var tenantId = GetRequiredService<ICurrentTenant>().Id;
        var roles = GetRequiredService<IIdentityRoleRepository>();
        var role = await roles.FindByNormalizedNameAsync("ADMIN")
                   ?? await roles.InsertAsync(new IdentityRole(Guid.NewGuid(), "admin", tenantId));
        var user = new IdentityUser(Guid.NewGuid(), name, $"{name}@example.test", tenantId);
        user.AddRole(role.Id);
        await GetRequiredService<IIdentityUserRepository>().InsertAsync(user, autoSave: true);
        return await GetRequiredService<Microsoft.AspNetCore.Identity.IUserClaimsPrincipalFactory<IdentityUser>>()
            .CreateAsync(user);
    });

    private static Task<IdentityUserDto> CreateAsync(IIdentityUserAppService service, string login, string email, bool isActive = true)
        => service.CreateAsync(new IdentityUserCreateDto { UserName = login, Email = email, Password = "Test123!email", IsActive = isActive });

    private static async Task WaitForDatabaseLockAsync(int firstPid, int secondPid, Task losingWrite)
    {
        await using var observer = new NpgsqlConnection(AbpAdminTestPg.ContainerConnectionString);
        await observer.OpenAsync();
        await using var query = new NpgsqlCommand("SELECT @first = ANY(pg_blocking_pids(@second))", observer);
        query.Parameters.AddWithValue("first", firstPid);
        query.Parameters.AddWithValue("second", secondPid);
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(30))
        {
            if ((bool)(await query.ExecuteScalarAsync())!) return;
            if (losingWrite.IsCompleted)
            {
                await losingWrite;
                throw new InvalidOperationException("Expected the second database write to wait for the first transaction.");
            }
            await Task.Delay(30);
        }
        throw new TimeoutException("PostgreSQL did not report the second write waiting on the first transaction.");
    }
}
