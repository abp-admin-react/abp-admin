using AbpAdmin.Biz.Template.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.Biz.Template.Data;

public class BizProjectConfig : IEntityTypeConfiguration<BizProject>
{
    public void Configure(EntityTypeBuilder<BizProject> b)
    {
        b.ToTable(BizTemplateConsts.DbTablePrefix + "Projects", BizTemplateConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.Name).IsRequired().HasMaxLength(BizTemplateConsts.MaxNameLength);
        b.Property(x => x.Description).HasMaxLength(BizTemplateConsts.MaxDescriptionLength);
        b.HasIndex(x => x.IsActive);
        b.HasIndex(x => x.CreatorId);
    }
}
