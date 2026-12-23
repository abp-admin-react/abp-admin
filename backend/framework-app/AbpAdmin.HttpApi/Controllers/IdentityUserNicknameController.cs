using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Identity;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Identity;

namespace AbpAdmin.Controllers;

[Authorize(IdentityPermissions.Users.Default)]
[Route("api/identity/users/by-nickname")]
[ClientErrorAudience(ClientErrorAudience.AdminCompatibility)]
public class IdentityUserNicknameController(IEmployeeProfileAppService users) : AbpAdminController
{
    [Authorize(IdentityPermissions.Users.Create)]
    [HttpPost]
    public Task<IdentityUserDto> CreateAsync([FromBody] CreateUserWithNicknameDto input)
        => users.CreateAsync(input);

    [Authorize(AbpAdminPermissions.OrganizationUnits.Default)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    [HttpGet("/api/identity/users/department-options")]
    public Task<List<EmployeeDepartmentDto>> GetDepartmentsAsync([FromQuery] Guid? userId = null)
        => users.GetDepartmentsAsync(userId);

    [Authorize(IdentityPermissions.Users.Update)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.Default)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    [HttpPut("/api/identity/users/{id:guid}/with-departments")]
    public Task<IdentityUserDto> UpdateAsync(Guid id, [FromBody] UpdateEmployeeWithDepartmentsDto input)
        => users.UpdateAsync(id, input);
}
