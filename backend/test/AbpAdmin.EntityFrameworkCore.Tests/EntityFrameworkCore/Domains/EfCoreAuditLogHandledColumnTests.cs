using System.Threading.Tasks;
using AbpAdmin.AuditLogs;
using Shouldly;
using Volo.Abp.AuditLogging;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Domains;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreAuditLogHandledColumnTests : AbpAdminEntityFrameworkCoreTestBase
{
    [Fact]
    public async Task AuditLog_Model_Should_Have_Handled_Mapped_Columns()
    {
        var repository = GetRequiredService<IRepository<AuditLog>>();

        await WithUnitOfWorkAsync(async () =>
        {
            var dbContext = await repository.GetDbContextAsync();
            var entityType = dbContext.Model.FindEntityType(typeof(AuditLog));
            entityType.ShouldNotBeNull();

            foreach (var propertyName in new[]
                     {
                         AuditLogHandleConsts.HandledAtPropertyName,
                         AuditLogHandleConsts.HandledByUserIdPropertyName,
                         AuditLogHandleConsts.HandledByNamePropertyName,
                         AuditLogHandleConsts.HandledNotePropertyName
                     })
            {
                entityType.FindProperty(propertyName).ShouldNotBeNull(
                    $"AuditLog 缺少扩展属性映射列 {propertyName}（检查 AbpAdminEfCoreEntityExtensionMappings.Configure）");
            }
        });
    }
}
