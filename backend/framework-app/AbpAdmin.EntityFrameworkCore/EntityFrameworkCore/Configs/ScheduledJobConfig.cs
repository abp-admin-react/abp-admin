using AbpAdmin.ScheduledJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class ScheduledJobConfig : IEntityTypeConfiguration<ScheduledJob>
{
    public void Configure(EntityTypeBuilder<ScheduledJob> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "ScheduledJobs", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.Name).IsRequired().HasMaxLength(ScheduledJobConsts.MaxNameLength);
        b.Property(x => x.JobType).IsRequired().HasMaxLength(ScheduledJobConsts.MaxJobTypeLength);
        b.Property(x => x.CronExpression).IsRequired().HasMaxLength(ScheduledJobConsts.MaxCronExpressionLength);
        b.Property(x => x.Description).HasMaxLength(ScheduledJobConsts.MaxDescriptionLength);
        b.Property(x => x.LastRunMessage).HasMaxLength(ScheduledJobConsts.MaxMessageLength);
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.IsEnabled });
    }
}

public class ScheduledJobExecutionConfig : IEntityTypeConfiguration<ScheduledJobExecution>
{
    public void Configure(EntityTypeBuilder<ScheduledJobExecution> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "ScheduledJobExecutions", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.Message).HasMaxLength(ScheduledJobConsts.MaxMessageLength);
        b.HasIndex(x => new { x.ScheduledJobId, x.StartTime }).IsDescending(false, true);
        b.HasIndex(x => new { x.TenantId, x.CreationTime });
    }
}
