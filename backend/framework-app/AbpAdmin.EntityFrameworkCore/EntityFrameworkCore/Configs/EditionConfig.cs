using AbpAdmin.Editions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class EditionConfig : IEntityTypeConfiguration<Edition>
{
    public void Configure(EntityTypeBuilder<Edition> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "Editions", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.DisplayName).IsRequired().HasMaxLength(EditionConsts.MaxDisplayNameLength);
        b.HasIndex(x => x.DisplayName);
    }
}
