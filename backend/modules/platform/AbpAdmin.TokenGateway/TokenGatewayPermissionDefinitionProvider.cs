using AbpAdmin.TokenGateway.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.TokenGateway;

public class TokenGatewayPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(TokenGatewayPermissions.GroupName, LocalizableString.Create<TokenGatewayResource>("Permission:TokenGateway"));
        var plans = group.AddPermission(TokenGatewayPermissions.Plans.Default, LocalizableString.Create<TokenGatewayResource>("Permission:Plans"),
            multiTenancySide: MultiTenancySides.Host);
        plans.AddChild(TokenGatewayPermissions.Plans.Manage, LocalizableString.Create<TokenGatewayResource>("Permission:ManagePlans"),
            multiTenancySide: MultiTenancySides.Host);
    }
}
