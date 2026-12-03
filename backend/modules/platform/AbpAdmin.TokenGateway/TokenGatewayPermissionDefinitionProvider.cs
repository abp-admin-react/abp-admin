using AbpAdmin.TokenGateway.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.TokenGateway;

/// <summary>
/// 宿主套餐价目的权限定义。
/// </summary>
public class TokenGatewayPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(TokenGatewayPermissions.GroupName, LocalizableString.Create<TokenGatewayResource>("Permission:TokenGateway"));
        // 套餐价目是宿主全局数据，授予方限定宿主。
        var plans = group.AddPermission(TokenGatewayPermissions.Plans.Default, LocalizableString.Create<TokenGatewayResource>("Permission:Plans"),
            multiTenancySide: MultiTenancySides.Host);
        plans.AddChild(TokenGatewayPermissions.Plans.Manage, LocalizableString.Create<TokenGatewayResource>("Permission:ManagePlans"),
            multiTenancySide: MultiTenancySides.Host);
    }
}
