using AbpAdmin.OperationLogs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class OperationLogConfig : IEntityTypeConfiguration<OperationLog>
{
    public void Configure(EntityTypeBuilder<OperationLog> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "OperationLogs", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.Type).IsRequired().HasMaxLength(OperationLogConsts.MaxTypeLength);
        b.Property(x => x.SubType).IsRequired().HasMaxLength(OperationLogConsts.MaxSubTypeLength);
        b.Property(x => x.Action).HasMaxLength(OperationLogConsts.MaxActionLength);
        b.Property(x => x.Extra).HasMaxLength(OperationLogConsts.MaxExtraLength);
        b.Property(x => x.CorrelationId).HasMaxLength(OperationLogConsts.MaxCorrelationIdLength);
        b.HasIndex(x => new { x.TenantId, x.ExecutionTime });
        b.HasIndex(x => new { x.TenantId, x.UserId });
        b.HasIndex(x => new { x.TenantId, x.CorrelationId });
    }
}
