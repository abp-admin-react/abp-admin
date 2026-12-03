using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Identity;

namespace AbpAdmin.Controllers;

[Route("api/identity/users/by-nickname")]
[ClientErrorAudience(ClientErrorAudience.AdminCompatibility)]
[Authorize(IdentityPermissions.Users.Create)]
public class IdentityUserNicknameController(IIdentityUserAppService users) : AbpAdminController
{
    [HttpPost]
    public Task<IdentityUserDto> CreateAsync([FromBody] CreateUserWithNicknameDto input)
        => users.CreateAsync(input.ToIdentityInput());
}
