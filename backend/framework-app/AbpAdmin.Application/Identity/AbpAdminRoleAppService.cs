using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.DataScopes;
using AbpAdmin.OperationLogs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IIdentityRoleAppService), typeof(IdentityRoleAppService))]
[Volo.Abp.RemoteService(false)]
public class AbpAdminRoleAppService : IdentityRoleAppService
{
    private readonly IIdentityUserRepository _userRepository;
    private readonly OperationLogCommitter _operationLogCommitter;
    private readonly Volo.Abp.Tracing.ICorrelationIdProvider _correlationIdProvider;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AbpAdminRoleAppService(
        IdentityRoleManager roleManager,
        IIdentityRoleRepository roleRepository,
        IIdentityUserRepository userRepository,
        OperationLogCommitter operationLogCommitter,
        Volo.Abp.Tracing.ICorrelationIdProvider correlationIdProvider,
        IHttpContextAccessor httpContextAccessor)
        : base(roleManager, roleRepository)
    {
        _userRepository = userRepository;
        _operationLogCommitter = operationLogCommitter;
        _correlationIdProvider = correlationIdProvider;
        _httpContextAccessor = httpContextAccessor;
    }

    [Authorize(IdentityPermissions.Roles.Create)]
    public override async Task<IdentityRoleDto> CreateAsync(IdentityRoleCreateDto input)
    {
        await CheckUnusedRoleKeyAsync(input.Name);
        if (input.IsDefault) throw new BusinessException(ClientErrors.ClientErrorCodes.Forbidden);
        return await base.CreateAsync(input);
    }

    private async Task CheckUnusedRoleKeyAsync(string name)
    {
        OrganizationUnitRoleConferralGuard.EnsureNotAdminRole(name);
        var grants = LazyServiceProvider.LazyGetRequiredService<IPermissionGrantRepository>();
        var scopes = LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<RoleDataScope, Guid>>();
        if ((await grants.GetListAsync(Volo.Abp.Authorization.Permissions.RolePermissionValueProvider.ProviderName, name))
                .Any(row => row.TenantId == CurrentTenant.Id) ||
            await AsyncExecuter.AnyAsync((await scopes.GetQueryableAsync()).Where(scope =>
                scope.TenantId == CurrentTenant.Id && scope.RoleName == name)))
            throw new UserFriendlyException("当前租户下该名称已有授权或数据范围，请先核对其归属，或换用其他角色名。");
    }

    [Authorize(IdentityPermissions.Roles.Update)]
    public override async Task<IdentityRoleDto> UpdateAsync(Guid id, IdentityRoleUpdateDto input)
    {
        var role = await RoleManager.GetByIdAsync(id);
        if (role.Name != input.Name)
        {
            OrganizationUnitRoleConferralGuard.EnsureNotAdminRole(role.Name);
            await CheckUnusedRoleKeyAsync(input.Name);
        }
        if (input.IsDefault)
        {
            OrganizationUnitRoleConferralGuard.EnsureNotAdminRole(role.Name);
            if (!role.IsDefault) throw new BusinessException(ClientErrors.ClientErrorCodes.Forbidden);
        }
        var remark = input.GetProperty<string>(RoleRemarkConsts.PropertyName);
        if (remark is null)
        {
            input.RemoveProperty(RoleRemarkConsts.PropertyName);
            return await base.UpdateAsync(id, input);
        }

        if (input.Name != role.Name || input.IsDefault != role.IsDefault || input.IsPublic != role.IsPublic ||
            input.ExtraProperties.Count != 1)
        {
            return await base.UpdateAsync(id, input);
        }

        role.SetConcurrencyStampIfNotNull(input.ConcurrencyStamp);
        role.SetProperty(RoleRemarkConsts.PropertyName, remark);
        await RoleRepository.UpdateAsync(role, autoSave: true);
        return ObjectMapper.Map<IdentityRole, IdentityRoleDto>(role);
    }

    /// <summary>仅删除未绑定用户或部门的角色。已删除的角色可重复提交。</summary>
    [Authorize(IdentityPermissions.Roles.Delete)]
    [UnitOfWork(isTransactional: true)]
    public override async Task DeleteAsync(Guid id)
    {
        var role = await LazyServiceProvider.LazyGetRequiredService<IRolePermissionTarget>().LockForDeletionAsync(id);
        if (role == null)
        {
            return;
        }
        OrganizationUnitRoleConferralGuard.EnsureNotAdminRole(role.Name);

        var userCount = await _userRepository.GetCountAsync(roleId: id);
        if (userCount > 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Identity.RoleHasUsers)
                .WithData("RoleName", role.Name)
                .WithData("Count", userCount);
        }

        var units = await LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<OrganizationUnit, Guid>>()
            .GetQueryableAsync();
        var departmentCount = await AsyncExecuter.CountAsync(units.Where(unit => unit.Roles.Any(link => link.RoleId == id)));
        if (departmentCount > 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Identity.RoleHasDepartments)
                .WithData("RoleName", role.Name)
                .WithData("Count", departmentCount);
        }

        await base.DeleteAsync(id);

        await _operationLogCommitter.WriteAsync(new OperationLogEntry
        {
            Type = "身份管理",
            SubType = "删除角色",
            BizId = id.ToString(),
            Action = $"删除了角色 {role.Name}",
            Success = true,
            RequestMethod = "DELETE",
            RequestUrl = $"/api/identity/roles/{id}",
            CorrelationId = _correlationIdProvider.Get(),
            ClientIpAddress = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString(),
        });
    }
}
