using AbpAdmin.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class NotificationBroadcastConfig : IEntityTypeConfiguration<NotificationBroadcast>
{
    public void Configure(EntityTypeBuilder<NotificationBroadcast> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "NotificationBroadcasts", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.TargetType).IsRequired().HasMaxLength(NotificationBroadcastConsts.MaxTargetTypeLength);
        b.Property(x => x.NotificationMethods).IsRequired().HasMaxLength(NotificationBroadcastConsts.MaxNotificationMethodsLength);
        b.Property(x => x.Title).IsRequired().HasMaxLength(NotificationBroadcastConsts.MaxTitleLength);
        b.Property(x => x.Body).IsRequired();
        b.Property(x => x.State).IsRequired().HasMaxLength(NotificationBroadcastConsts.MaxStateLength);
        b.HasIndex(x => new { x.TenantId, x.CreationTime });
    }
}
