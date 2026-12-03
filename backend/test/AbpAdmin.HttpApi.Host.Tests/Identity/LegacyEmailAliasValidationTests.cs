using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

public class LegacyEmailAliasValidationTests
{
    [RequiresHostDatabaseFact]
    public async Task Host_projects_both_directions_of_a_historical_email_login_collision()
    {
        var host = await HostTestBed.HostTask;
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var transaction = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        var admin = (await services.GetRequiredService<IdentityUserManager>().FindByNameAsync("admin")).ShouldNotBeNull();
        using var signedIn = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, admin.Id.ToString()), new Claim(AbpClaimTypes.UserName, admin.UserName),
            new Claim(AbpClaimTypes.Role, "admin"),
        ], "test")));

        var db = await services.GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
        var suffix = Guid.NewGuid().ToString("N");
        var alias = $"alias-{suffix}@example.test";
        var email = $"actual-{suffix}@example.test";
        // Reproduce a row created before new email-shaped login names had to match the account's email.
        db.Users.Add(new Volo.Abp.Identity.IdentityUser(Guid.NewGuid(), alias, email));
        await db.SaveChangesAsync();

        var users = services.GetRequiredService<IIdentityUserAppService>();
        foreach (var (login, mailbox, code, abpError) in new[]
        {
            ("ordinary-" + suffix, alias, AbpAdminDomainErrorCodes.Identity.DuplicateEmail, nameof(IdentityErrorDescriber.InvalidEmail)),
            (email, $"other-{suffix}@example.test", AbpAdminDomainErrorCodes.Identity.LoginEmailMismatch, nameof(IdentityErrorDescriber.InvalidUserName)),
        })
        {
            var error = await Should.ThrowAsync<BusinessException>(() => users.CreateAsync(new IdentityUserCreateDto
            {
                UserName = login, Email = mailbox, IsActive = true, Password = "Secret!1234",
            }));
            error.Code.ShouldBe(code);
            var original = error.InnerException.ShouldBeOfType<AbpIdentityResultException>();
            original.IdentityResult.Errors.Select(e => e.Code).ShouldContain(abpError);
        }
        // All fixtures belong to this transaction and are rolled back on disposal.
    }
}
