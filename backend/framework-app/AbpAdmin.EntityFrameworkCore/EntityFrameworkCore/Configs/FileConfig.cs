using AbpAdmin.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class FileThumbnailConfig : IEntityTypeConfiguration<FileThumbnail>
{
    public void Configure(EntityTypeBuilder<FileThumbnail> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "FileThumbnails", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.BlobName).HasMaxLength(128);
        b.Property(x => x.FailureReason).HasMaxLength(512);
        b.HasIndex(x => new { x.TenantId, x.FileId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.State });
        b.HasIndex(x => x.State);
    }
}

public class FileShareLinkConfig : IEntityTypeConfiguration<FileShareLink>
{
    public void Configure(EntityTypeBuilder<FileShareLink> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "FileShareLinks", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.Token).IsRequired().HasMaxLength(FileShareLinkConsts.MaxTokenLength);
        b.HasIndex(x => x.Token).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.FileId });
    }
}
