using AbpAdmin.DataScopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace AbpAdmin.EntityFrameworkCore.Configs;

public class RoleDataScopeConfig : IEntityTypeConfiguration<RoleDataScope>
{
    public void Configure(EntityTypeBuilder<RoleDataScope> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "RoleDataScopes", AbpAdminConsts.DbSchema);
        b.ConfigureByConvention();
        b.Property(x => x.RoleName).IsRequired().HasMaxLength(RoleDataScopeConsts.MaxRoleNameLength);
        b.HasIndex(x => new { x.TenantId, x.RoleName, x.Purpose }).IsUnique().AreNullsDistinct(false);
        b.HasMany(x => x.CustomOrganizationUnits)
            .WithOne()
            .HasForeignKey(x => x.RoleDataScopeId)
            .IsRequired();
    }
}

public class RoleDataScopeOrganizationUnitConfig : IEntityTypeConfiguration<RoleDataScopeOrganizationUnit>
{
    public void Configure(EntityTypeBuilder<RoleDataScopeOrganizationUnit> b)
    {
        b.ToTable(AbpAdminConsts.DbTablePrefix + "RoleDataScopeOrganizationUnits", AbpAdminConsts.DbSchema);
        b.HasKey(x => new { x.RoleDataScopeId, x.OrganizationUnitId });
    }
}
