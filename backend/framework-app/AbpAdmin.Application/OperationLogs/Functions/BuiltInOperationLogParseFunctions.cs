using System;
using System.Threading.Tasks;
using AbpAdmin.Menus;
using AbpAdmin.ScheduledJobs;
using AbpAdmin.Tenants;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.OperationLogs;

public class UserOperationLogParseFunction : OperationLogParseFunctionBase, ITransientDependency
{
    private readonly IIdentityUserRepository _userRepository;

    public UserOperationLogParseFunction(
        IDistributedCache<OperationLogNameCacheItem> cache,
        IIdentityUserRepository userRepository)
        : base(cache)
    {
        _userRepository = userRepository;
    }

    public override string Name => "user";

    protected override async ValueTask<string?> FindNameAsync(Guid id)
        => (await _userRepository.FindAsync(id))?.UserName;
}

public class RoleOperationLogParseFunction : OperationLogParseFunctionBase, ITransientDependency
{
    private readonly IIdentityRoleRepository _roleRepository;

    public RoleOperationLogParseFunction(
        IDistributedCache<OperationLogNameCacheItem> cache,
        IIdentityRoleRepository roleRepository)
        : base(cache)
    {
        _roleRepository = roleRepository;
    }

    public override string Name => "role";

    protected override async ValueTask<string?> FindNameAsync(Guid id)
        => (await _roleRepository.FindAsync(id))?.Name;
}

public class OrganizationUnitOperationLogParseFunction : OperationLogParseFunctionBase, ITransientDependency
{
    private readonly IOrganizationUnitRepository _organizationUnitRepository;

    public OrganizationUnitOperationLogParseFunction(
        IDistributedCache<OperationLogNameCacheItem> cache,
        IOrganizationUnitRepository organizationUnitRepository)
        : base(cache)
    {
        _organizationUnitRepository = organizationUnitRepository;
    }

    public override string Name => "ou";

    protected override async ValueTask<string?> FindNameAsync(Guid id)
        => (await _organizationUnitRepository.FindAsync(id))?.DisplayName;
}

public class TenantOperationLogParseFunction : OperationLogParseFunctionBase, ITransientDependency
{
    private readonly ITenantRepository _tenantRepository;

    public TenantOperationLogParseFunction(
        IDistributedCache<OperationLogNameCacheItem> cache,
        ITenantRepository tenantRepository)
        : base(cache)
    {
        _tenantRepository = tenantRepository;
    }

    public override string Name => "tenant";

    protected override async ValueTask<string?> FindNameAsync(Guid id)
        => (await _tenantRepository.FindAsync(id))?.Name;
}

public class TenantPackageOperationLogParseFunction : OperationLogParseFunctionBase, ITransientDependency
{
    private readonly IRepository<TenantPackage, Guid> _tenantPackageRepository;

    public TenantPackageOperationLogParseFunction(
        IDistributedCache<OperationLogNameCacheItem> cache,
        IRepository<TenantPackage, Guid> tenantPackageRepository)
        : base(cache)
    {
        _tenantPackageRepository = tenantPackageRepository;
    }

    public override string Name => "tenantPackage";

    protected override async ValueTask<string?> FindNameAsync(Guid id)
        => (await _tenantPackageRepository.FindAsync(id))?.Name;
}

public class MenuOperationLogParseFunction : OperationLogParseFunctionBase, ITransientDependency
{
    private readonly IRepository<Menu, Guid> _menuRepository;

    public MenuOperationLogParseFunction(
        IDistributedCache<OperationLogNameCacheItem> cache,
        IRepository<Menu, Guid> menuRepository)
        : base(cache)
    {
        _menuRepository = menuRepository;
    }

    public override string Name => "menu";

    protected override async ValueTask<string?> FindNameAsync(Guid id)
        => (await _menuRepository.FindAsync(id))?.Title;
}

public class ScheduledJobOperationLogParseFunction : OperationLogParseFunctionBase, ITransientDependency
{
    private readonly IRepository<ScheduledJob, Guid> _scheduledJobRepository;

    public ScheduledJobOperationLogParseFunction(
        IDistributedCache<OperationLogNameCacheItem> cache,
        IRepository<ScheduledJob, Guid> scheduledJobRepository)
        : base(cache)
    {
        _scheduledJobRepository = scheduledJobRepository;
    }

    public override string Name => "scheduledJob";

    protected override async ValueTask<string?> FindNameAsync(Guid id)
        => (await _scheduledJobRepository.FindAsync(id))?.Name;
}
