using AbpAdmin.Menus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class MenuConfig : IEntityTypeConfiguration<Menu>
{
    public void Configure(EntityTypeBuilder<Menu> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "Menus", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.Title).IsRequired().HasMaxLength(MenuConsts.MaxTitleLength);
        b.Property(x => x.Name).HasMaxLength(MenuConsts.MaxNameLength);
        b.Property(x => x.Path).HasMaxLength(MenuConsts.MaxPathLength);
        b.Property(x => x.Icon).HasMaxLength(MenuConsts.MaxIconLength);
        b.Property(x => x.PermissionName).HasMaxLength(MenuConsts.MaxPermissionNameLength);
        b.Property(x => x.Remark).HasMaxLength(MenuConsts.MaxRemarkLength);
        b.HasIndex(x => new { x.TenantId, x.Path }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ParentId });
    }
}
