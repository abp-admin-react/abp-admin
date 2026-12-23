using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Identity;
using Volo.Abp.Json;
using Volo.Abp.Uow;

namespace AbpAdmin.Gdpr.Providers;

public class IdentityGdprDataProvider(
    IdentityUserManager userManager,
    IIdentityUserRepository userRepository,
    IDistributedEventBus distributedEventBus,
    IJsonSerializer jsonSerializer) :
    IDistributedEventHandler<GdprUserDataRequestedEto>,
    ITransientDependency
{
    public const string ProviderName = "Identity";

    [UnitOfWork]
    public virtual async Task HandleEventAsync(GdprUserDataRequestedEto eventData)
    {
        var user = await userRepository.FindAsync(eventData.UserId);
        if (user == null)
        {
            return;
        }

        var roles = await userManager.GetRolesAsync(user);
        var organizationUnits = await userManager.GetOrganizationUnitsAsync(user);
        var claims = await userManager.GetClaimsAsync(user);

        var payload = new
        {
            user.UserName,
            user.Email,
            user.Name,
            user.Surname,
            Nickname = user.GetProperty<string>(UserNickname.PropertyName),
            user.PhoneNumber,
            user.IsActive,
            user.EmailConfirmed,
            user.PhoneNumberConfirmed,
            user.CreationTime,
            Roles = roles,
            OrganizationUnits = organizationUnits.Select(ou => new { ou.Code, ou.DisplayName }),
            Claims = claims.Select(c => new { c.Type, c.Value })
        };

        await distributedEventBus.PublishAsync(eventData.Prepared(ProviderName, jsonSerializer.Serialize(payload)));
    }
}
