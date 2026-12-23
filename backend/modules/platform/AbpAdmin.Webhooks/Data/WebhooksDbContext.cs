using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.Webhooks;

[ConnectionStringName(AbpAdminWebhooksConsts.ConnectionStringName)]
public class WebhooksDbContext : AbpDbContext<WebhooksDbContext>
{
    public DbSet<WebhookSubscription> Subscriptions { get; set; } = default!;
    public DbSet<WebhookSubscriptionEvent> SubscriptionEvents { get; set; } = default!;
    public DbSet<WebhookSendRecord> SendRecords { get; set; } = default!;

    public WebhooksDbContext(DbContextOptions<WebhooksDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<WebhookSubscription>(b =>
        {
            b.ToTable(AbpAdminWebhooksConsts.DbTablePrefix + "Subscriptions");
            b.ConfigureByConvention();

            b.Property(x => x.WebhookUri).IsRequired().HasMaxLength(WebhooksConsts.MaxWebhookUriLength);
            b.Property(x => x.Secret).IsRequired().HasMaxLength(WebhooksConsts.MaxSecretLength);
            b.Property(x => x.Description).HasMaxLength(WebhooksConsts.MaxDescriptionLength);

            b.HasIndex(x => new { x.TenantId, x.IsActive });

            b.HasMany(x => x.Events)
                .WithOne()
                .HasForeignKey(e => e.SubscriptionId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WebhookSubscriptionEvent>(b =>
        {
            b.ToTable(AbpAdminWebhooksConsts.DbTablePrefix + "SubscriptionEvents");
            b.ConfigureByConvention();

            b.HasKey(e => new { e.SubscriptionId, e.EventName });

            b.Property(x => x.EventName).IsRequired().HasMaxLength(WebhooksConsts.MaxEventNameLength);

            b.HasIndex(x => x.EventName);
        });

        builder.Entity<WebhookSendRecord>(b =>
        {
            b.ToTable(AbpAdminWebhooksConsts.DbTablePrefix + "SendRecords");
            b.ConfigureByConvention();

            b.Property(x => x.EventName).IsRequired().HasMaxLength(WebhooksConsts.MaxEventNameLength);
            b.Property(x => x.Payload).IsRequired().HasMaxLength(WebhooksConsts.MaxPayloadLength);
            b.Property(x => x.ResponseBody).HasMaxLength(AbpAdminWebhooksConsts.MaxResponseBodyLength);

            b.HasIndex(x => new { x.SubscriptionId, x.CreationTime });
            b.HasIndex(x => x.Succeeded);
        });
    }
}
