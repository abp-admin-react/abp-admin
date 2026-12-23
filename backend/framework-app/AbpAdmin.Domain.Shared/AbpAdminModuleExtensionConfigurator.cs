using System;
using System.ComponentModel.DataAnnotations;
using AbpAdmin.Editions;
using AbpAdmin.Identity;
using AbpAdmin.Tenants;
using Volo.Abp.ObjectExtending;
using Volo.Abp.Threading;

namespace AbpAdmin;

public static class AbpAdminModuleExtensionConfigurator
{
    private static readonly OneTimeRunner OneTimeRunner = new OneTimeRunner();

    public static void Configure()
    {
        OneTimeRunner.Run(ConfigureExtraProperties);
    }

    private static void ConfigureExtraProperties()
    {
        ObjectExtensionManager.Instance.Modules()
            .ConfigureIdentity(identity => identity.ConfigureUser(user =>
                user.AddOrUpdateProperty<string>(UserNickname.PropertyName)));

        ObjectExtensionManager.Instance.Modules()
            .ConfigureIdentity(identity => identity.ConfigureRole(role =>
                role.AddOrUpdateProperty<string>(RoleRemarkConsts.PropertyName, property =>
                {
                    property.Attributes.Add(new StringLengthAttribute(RoleRemarkConsts.MaxLength));
                })));

        ObjectExtensionManager.Instance.Modules()
            .ConfigureTenantManagement(tenantManagement =>
            {
                tenantManagement.ConfigureTenant(tenant =>
                {
                    tenant.AddOrUpdateProperty<TenantActivationStateEnum>(
                        AbpAdminTenantConsts.ActivationStatePropertyName,
                        property =>
                        {
                            property.DefaultValue = TenantActivationStateEnum.Active;

                            property.Attributes.RemoveAll(a => a is RequiredAttribute);
                        });

                    tenant.AddOrUpdateProperty<DateTime?>(
                        AbpAdminTenantConsts.ActivationEndDatePropertyName);

                    tenant.AddOrUpdateProperty<DateTime?>(
                        AbpAdminTenantConsts.EditionEndDateUtcPropertyName);

                    tenant.AddOrUpdateProperty<Guid?>(
                        EditionConsts.TenantEditionPropertyName);
                });
            });
    }
}
