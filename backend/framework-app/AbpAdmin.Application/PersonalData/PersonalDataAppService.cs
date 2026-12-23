using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;

namespace AbpAdmin.PersonalData;

[Authorize]
public class PersonalDataAppService : AbpAdminAppService, IPersonalDataAppService
{
    public virtual Task<PersonalDataDto> GetAsync()
    {
        return Task.FromResult(new PersonalDataDto
        {
            UserName = CurrentUser.UserName,
            Email = CurrentUser.Email,
            Name = CurrentUser.Name,
            Surname = CurrentUser.SurName,
            PhoneNumber = CurrentUser.PhoneNumber,
            Roles = CurrentUser.Roles ?? [],
            TenantName = CurrentTenant.Name
        });
    }
}
