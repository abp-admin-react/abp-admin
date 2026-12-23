using AbpAdmin.DataDictionaries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class DataDictionaryItemMetaConfig : IEntityTypeConfiguration<DataDictionaryItemMeta>
{
    public void Configure(EntityTypeBuilder<DataDictionaryItemMeta> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "DataDictionaryItemMetas", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.DictionaryCode).IsRequired().HasMaxLength(DataDictionaryItemMetaConsts.MaxDictionaryCodeLength);
        b.Property(x => x.ItemCode).IsRequired().HasMaxLength(DataDictionaryItemMetaConsts.MaxItemCodeLength);
        b.Property(x => x.TagType).HasMaxLength(DataDictionaryItemMetaConsts.MaxTagTypeLength);
        b.HasIndex(x => new { x.TenantId, x.DictionaryCode, x.ItemCode }).IsUnique();
    }
}
