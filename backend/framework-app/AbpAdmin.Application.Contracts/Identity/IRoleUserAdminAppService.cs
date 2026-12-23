using System;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

/// <summary>查询角色成员，分配和改派角色由员工管理接口处理。</summary>
public interface IRoleUserAdminAppService : IApplicationService
{
    Task<PagedResultDto<IdentityRoleDto>> QueryRolesAsync(GridQueryInput input);

    Task<RoleUsageDto> QueryUsageAsync(Guid roleId, GridQueryInput input);

    Task<PagedResultDto<RoleUserDto>> QueryAsync(Guid roleId, GridQueryInput input);

    Task<PagedResultDto<RoleUserDto>> GetListAsync(Guid roleId, PagedAndSortedResultRequestDto input);
}
