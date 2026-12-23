using AbpAdmin.TextTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class TextTemplateContentConfig : IEntityTypeConfiguration<TextTemplateContent>
{
    public void Configure(EntityTypeBuilder<TextTemplateContent> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "TextTemplateContents", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.Name).IsRequired().HasMaxLength(128);
        b.Property(x => x.CultureName).HasMaxLength(16);
        b.Property(x => x.Content).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Name, x.CultureName }).IsUnique();
    }
}
