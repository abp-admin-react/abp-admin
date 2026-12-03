using AbpAdmin.Menus;
using AbpAdmin.TokenGateway.Localization;
using Microsoft.Extensions.Localization;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.TokenGateway;

[ExposeServices(typeof(IRolePermissionUsageContributor))]
public sealed class TokenGatewayRolePermissionUsageContributor(IStringLocalizer<TokenGatewayResource> text)
    : IRolePermissionUsageContributor, ITransientDependency
{
    public IEnumerable<RolePermissionUsage> GetUsages() =>
    [
        new(TokenGatewayPermissions.Plans.Default, text["Usage:PlanApi"], text["Usage:Plans"], false),
        new(TokenGatewayPermissions.Plans.Manage, text["Usage:PlanApi"], text["Usage:ManagePlans"], true)
    ];
}
