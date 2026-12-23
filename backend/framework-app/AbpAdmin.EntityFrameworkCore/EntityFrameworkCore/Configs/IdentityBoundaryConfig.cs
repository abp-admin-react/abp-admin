using AbpAdmin.Identity;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Modeling;
using Volo.Abp.Identity;

namespace AbpAdmin.EntityFrameworkCore.Configs;

internal static class IdentityBoundaryConfig
{
    internal static void ConfigureIdentityBoundaries(this ModelBuilder builder)
    {
        builder.Entity<MemberAccount>(b =>
        {
            b.ToTable("AppMembers");
            b.ConfigureByConvention();
            b.Property(m => m.Email).HasMaxLength(254).IsRequired();
            b.Property(m => m.NormalizedEmail).HasMaxLength(254).IsRequired();
            b.Property(m => m.Nickname).HasMaxLength(64).IsRequired();
            b.Property(m => m.Version).IsConcurrencyToken();
            b.HasIndex(m => new { m.TenantId, m.NormalizedEmail }).IsUnique().AreNullsDistinct(false);
        });
        builder.Entity<MemberLinkChallenge>(b =>
        {
            b.ToTable("AppMemberLinkChallenges");
            b.ConfigureByConvention();
            b.Property(c => c.Digest).HasMaxLength(64).IsRequired().IsConcurrencyToken();
            b.HasIndex(c => c.Digest).IsUnique();
            b.HasOne<MemberAccount>().WithOne().HasForeignKey<MemberLinkChallenge>(c => c.Id);
        });
        builder.Entity<EmployeeAccess>(b =>
        {
            b.ToTable("AppEmployeeAccess");
            b.ConfigureByConvention();
            b.Property(e => e.SessionVersion).IsConcurrencyToken();
            b.Property(e => e.MemberId).IsConcurrencyToken();
            b.HasOne<IdentityUser>().WithOne().HasForeignKey<EmployeeAccess>(e => e.Id);
            b.HasOne<MemberAccount>().WithOne().HasForeignKey<EmployeeAccess>(e => e.MemberId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(e => e.TenantId).HasFilter("\"IsBuiltIn\"").IsUnique().AreNullsDistinct(false);
        });
    }
}
