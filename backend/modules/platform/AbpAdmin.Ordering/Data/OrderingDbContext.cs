using AbpAdmin.Ordering.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.Ordering.Data;

/// <summary>
/// 订单与收款须共用 Default 连接，分别维护迁移历史。改用其他连接会使余额扣款与标记已支付无法原子提交。
/// 订单没有租户列，向租户开放会暴露宿主订单。
/// </summary>
[ConnectionStringName(OrderingConsts.ConnectionStringName)]
public class OrderingDbContext : AbpDbContext<OrderingDbContext>
{
    public DbSet<OrdOrder> Orders { get; set; } = default!;

    public DbSet<OrdQuote> Quotes { get; set; } = default!;

    public DbSet<OrdPaymentAnomalyLine> PaymentAnomalyLines { get; set; } = default!;

    public DbSet<OrdJobState> JobStates { get; set; } = default!;

    public OrderingDbContext(DbContextOptions<OrderingDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<OrdOrder>(b =>
        {
            b.ToTable(OrderingConsts.DbTablePrefix + "Orders");
            b.ConfigureByConvention();

            b.Property(x => x.OrderNo).IsRequired().HasMaxLength(OrderingConsts.MaxOrderNoLength);
            b.Property(x => x.Subject).IsRequired().HasMaxLength(OrderingConsts.MaxSubjectLength);
            b.Property(x => x.Currency).HasMaxLength(8);
            b.Property(x => x.Amount).HasPrecision(18, 2);
            b.Property(x => x.PayAmount).HasPrecision(28, 18);
            b.Property(x => x.ChannelTradeNo).HasMaxLength(OrderingConsts.MaxTradeNoLength);
            b.Property(x => x.RefundedAmount).HasPrecision(18, 2);
            b.Property(x => x.ClosedAt);
            b.Property(x => x.PayNetwork).HasMaxLength(32);

            b.HasIndex(x => x.OrderNo).IsUnique();
            b.HasIndex(x => x.UserId);

            b.HasIndex(x => x.CreationTime);

            b.HasIndex(x => x.Status);
            b.HasIndex(x => x.PaidAt)
                .HasFilter("\"Status\" = 1 AND \"OrderType\" = 2");
            b.HasIndex(x => x.ExpiresAt)
                .HasFilter("\"Status\" = 2 AND \"OrderType\" = 2");

            b.HasIndex(x => x.BalanceTxnId)
                .IsUnique()
                .HasFilter("\"OrderType\" = 1");
        });

        builder.Entity<OrdQuote>(b =>
        {
            b.ToTable(OrderingConsts.DbTablePrefix + "Quotes");
            b.ConfigureByConvention();

            b.Property(x => x.PayAmount).HasPrecision(28, 18);
            b.Property(x => x.UsdCnyRate).HasPrecision(18, 8);

            b.HasIndex(x => new { x.OrderId, x.PayMethod })
                .IsUnique()
                .HasFilter("\"Status\" = 1");
        });

        builder.Entity<OrdPaymentAnomalyLine>(b =>
        {
            b.ToTable(OrderingConsts.DbTablePrefix + "PaymentAnomalyLines");
            b.ConfigureByConvention();

            b.Property(x => x.ChannelTradeNo).HasMaxLength(OrderingConsts.MaxTradeNoLength);
            b.Property(x => x.Note).IsRequired().HasMaxLength(OrderingConsts.MaxNoteLength);
            b.Property(x => x.Amount).HasPrecision(28, 18);

            b.HasIndex(x => x.OrderId);
        });

        builder.Entity<OrdJobState>(b =>
        {
            b.ToTable(OrderingConsts.DbTablePrefix + "JobStates");
            b.ConfigureByConvention();

            b.Property(x => x.Id).HasMaxLength(128);
            b.Property(x => x.SkippedTxnsJson);
        });
    }
}
