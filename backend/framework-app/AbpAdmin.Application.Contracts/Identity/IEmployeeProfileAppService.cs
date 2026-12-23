using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

public interface IEmployeeProfileAppService : IApplicationService
{
    Task<List<EmployeeDepartmentDto>> GetDepartmentsAsync(Guid? userId);
    Task<IdentityUserDto> CreateAsync(CreateUserWithNicknameDto input);
    Task<IdentityUserDto> UpdateAsync(Guid id, UpdateEmployeeWithDepartmentsDto input);
}

public sealed class EmployeeDepartmentDto : OrganizationUnitDto
{
    public bool IsMember { get; set; }
    public string[] RoleNames { get; set; } = [];
}

public sealed class UpdateEmployeeWithDepartmentsDto : IdentityUserUpdateDto
{
    [Required]
    public Guid[] ExpectedOrganizationUnitIds { get; set; } = null!;

    [Required]
    public Guid[] OrganizationUnitIds { get; set; } = null!;
}
