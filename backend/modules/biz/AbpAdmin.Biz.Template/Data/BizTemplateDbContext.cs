using AbpAdmin.Biz.Template.Entities;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;

namespace AbpAdmin.Biz.Template.Data;

/// <summary>EF 的筛选器只对当前 DbContext 生效。即使与宿主共用数据库，去掉这里的筛选器也会让查询绕过角色数据范围。</summary>
[ConnectionStringName(BizTemplateConsts.ConnectionStringName)]
public class BizTemplateDbContext : DataScopeDbContext<BizTemplateDbContext>
{
    public DbSet<BizProject> BizProjects { get; set; }

    public DbSet<BizDataScopeDemo> BizDataScopeDemos { get; set; }

    public BizTemplateDbContext(DbContextOptions<BizTemplateDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfiguration(new BizProjectConfig());
        builder.ApplyConfiguration(new BizDataScopeDemoConfig());
    }
}
