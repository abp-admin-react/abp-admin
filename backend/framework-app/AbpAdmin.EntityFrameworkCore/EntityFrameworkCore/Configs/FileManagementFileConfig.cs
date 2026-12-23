using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class FileManagementFileConfig : IEntityTypeConfiguration<EasyAbp.FileManagement.Files.File>
{
    public void Configure(EntityTypeBuilder<EasyAbp.FileManagement.Files.File> b)
    {
        b.HasIndex(x => new { x.TenantId, x.FileType });
    }
}
