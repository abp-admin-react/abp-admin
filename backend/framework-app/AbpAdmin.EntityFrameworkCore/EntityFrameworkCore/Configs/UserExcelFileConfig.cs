using AbpAdmin.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class UserExcelFileConfig : IEntityTypeConfiguration<UserExcelFile>
{
    public void Configure(EntityTypeBuilder<UserExcelFile> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "UserExcelFiles", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.FileName).IsRequired().HasMaxLength(UserExcelFile.MaxFileNameLength);
        b.HasIndex(x => new { x.TenantId, x.CreatorId });
    }
}
