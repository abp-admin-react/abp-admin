using System;
using Microsoft.EntityFrameworkCore;
using AbpAdmin.Tenants;
using AbpAdmin.Identity;
using Volo.Abp.AuditLogging;
using Volo.Abp.Identity;
using Volo.Abp.ObjectExtending;
using Volo.Abp.TenantManagement;
using Volo.Abp.Threading;

namespace AbpAdmin.EntityFrameworkCore;

public static class AbpAdminEfCoreEntityExtensionMappings
{
    private static readonly OneTimeRunner OneTimeRunner = new OneTimeRunner();

    public static void Configure()
    {
        AbpAdminModuleExtensionConfigurator.Configure();

        OneTimeRunner.Run(() =>
        {
            ObjectExtensionManager.Instance.MapEfCoreProperty<IdentityUser, string>(
                UserNickname.PropertyName, (_, property) => property.HasMaxLength(UserNickname.MaxLength).IsRequired(false));

            ObjectExtensionManager.Instance
                .MapEfCoreProperty<Tenant, byte>(
                    AbpAdminTenantConsts.ActivationStatePropertyName,
                    (entityBuilder, propertyBuilder) =>
                    {
                        propertyBuilder.HasDefaultValue((byte)TenantActivationStateEnum.Active);
                    })
                .MapEfCoreProperty<Tenant, DateTime?>(
                    AbpAdminTenantConsts.ActivationEndDatePropertyName)
                .MapEfCoreProperty<Tenant, DateTime?>(
                    AbpAdminTenantConsts.EditionEndDateUtcPropertyName);

            ObjectExtensionManager.Instance
                .MapEfCoreProperty<AuditLog, DateTime?>(
                    AuditLogs.AuditLogHandleConsts.HandledAtPropertyName)
                .MapEfCoreProperty<AuditLog, Guid?>(
                    AuditLogs.AuditLogHandleConsts.HandledByUserIdPropertyName)
                .MapEfCoreProperty<AuditLog, string>(
                    AuditLogs.AuditLogHandleConsts.HandledByNamePropertyName,
                    (entityBuilder, propertyBuilder) =>
                    {
                        propertyBuilder.HasMaxLength(AuditLogs.AuditLogHandleConsts.MaxHandledByNameLength);
                    })
                .MapEfCoreProperty<AuditLog, string>(
                    AuditLogs.AuditLogHandleConsts.HandledNotePropertyName,
                    (entityBuilder, propertyBuilder) =>
                    {
                        propertyBuilder.HasMaxLength(AuditLogs.AuditLogHandleConsts.MaxNoteLength);
                    });
        });
    }
}
