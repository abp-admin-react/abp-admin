using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.DataDictionaries;
using AbpAdmin.DataScopes;
using AbpAdmin.Gdpr;
using AbpAdmin.Localization;
using AbpAdmin.EntityFrameworkCore.Configs;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.TenantManagement;
using Volo.Abp.TenantManagement.EntityFrameworkCore;
using EasyAbp.Abp.DataDictionary.EntityFrameworkCore;
using EasyAbp.FileManagement.EntityFrameworkCore;
using EasyAbp.NotificationService.EntityFrameworkCore;
using IdentityError = Microsoft.AspNetCore.Identity.IdentityError;
using IdentityErrorDescriber = Microsoft.AspNetCore.Identity.IdentityErrorDescriber;
using IdentityResult = Microsoft.AspNetCore.Identity.IdentityResult;

namespace AbpAdmin.EntityFrameworkCore;

[ReplaceDbContext(typeof(IIdentityDbContext))]
[ReplaceDbContext(typeof(ITenantManagementDbContext))]
[ConnectionStringName("Default")]
public class AbpAdminDbContext :
    DataScopeDbContext<AbpAdminDbContext>,
    ITenantManagementDbContext,
    IIdentityDbContext
{
    private const string ActiveEmailIndex = "UX_AbpUsers_TenantId_NormalizedEmail_Active";

    public DbSet<IdentityUser> Users { get; set; }
    public DbSet<IdentityRole> Roles { get; set; }
    public DbSet<IdentityClaimType> ClaimTypes { get; set; }
    public DbSet<OrganizationUnit> OrganizationUnits { get; set; }
    public DbSet<IdentitySecurityLog> SecurityLogs { get; set; }
    public DbSet<IdentityLinkUser> LinkUsers { get; set; }
    public DbSet<IdentityUserDelegation> UserDelegations { get; set; }
    public DbSet<IdentitySession> Sessions { get; set; }

    public DbSet<AbpAdmin.Identity.EmployeeAccess> EmployeeAccess { get; set; }
    public DbSet<AbpAdmin.Identity.MemberAccount> Members { get; set; }
    public DbSet<AbpAdmin.Identity.MemberLinkChallenge> MemberLinkChallenges { get; set; }
    public DbSet<AbpAdmin.Identity.UserExcelFile> UserExcelFiles { get; set; }

    public DbSet<AbpAdmin.Editions.Edition> Editions { get; set; }

    public DbSet<AbpAdmin.TextTemplates.TextTemplateContent> TextTemplateContents { get; set; }

    public DbSet<Language> Languages { get; set; }
    public DbSet<LanguageText> LanguageTexts { get; set; }

    public DbSet<RoleDataScope> RoleDataScopes { get; set; }
    public DbSet<RoleDataScopeOrganizationUnit> RoleDataScopeOrganizationUnits { get; set; }

    public DbSet<GdprRequest> GdprRequests { get; set; }
    public DbSet<GdprInfo> GdprInfos { get; set; }

    public DbSet<AbpAdmin.Files.FileThumbnail> FileThumbnails { get; set; }

    public DbSet<AbpAdmin.ScheduledJobs.ScheduledJob> ScheduledJobs { get; set; }
    public DbSet<AbpAdmin.ScheduledJobs.ScheduledJobExecution> ScheduledJobExecutions { get; set; }

    public DbSet<DataDictionaryItemMeta> DataDictionaryItemMetas { get; set; }

    public DbSet<AbpAdmin.Notifications.NotificationBroadcast> NotificationBroadcasts { get; set; }

    public DbSet<AbpAdmin.Files.FileShareLink> FileShareLinks { get; set; }

    public DbSet<AbpAdmin.Menus.Menu> Menus { get; set; }

    public DbSet<AbpAdmin.OperationLogs.OperationLog> OperationLogs { get; set; }

    public DbSet<Tenant> Tenants { get; set; }
    public DbSet<TenantConnectionString> TenantConnectionStrings { get; set; }

    public DbSet<AbpAdmin.Tenants.TenantPackage> TenantPackages { get; set; }

    public DbSet<AbpAdmin.Tenants.TenantPackageMenu> TenantPackageMenus { get; set; }

    public AbpAdminDbContext(DbContextOptions<AbpAdminDbContext> options)
        : base(options)
    {
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
               { SqlState: PostgresErrorCodes.UniqueViolation, TableName: "AbpUsers", ConstraintName: ActiveEmailIndex })
        {
            throw new AbpIdentityResultException(IdentityResult.Failed(new IdentityError
            {
                Code = nameof(IdentityErrorDescriber.DuplicateEmail),
                Description = "The email address is already in use.",
            }));
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureFeatureManagement();
        builder.ConfigureIdentity();
        builder.ConfigureIdentityBoundaries();
        builder.ConfigureOpenIddict();
        builder.ConfigureTenantManagement();
        builder.ConfigureBlobStoring();
        builder.ConfigureFileManagement();
        builder.ConfigureNotificationService();
        builder.ConfigureDataDictionary();

        builder.ApplyConfiguration(new EditionConfig());
        builder.ApplyConfiguration(new TextTemplateContentConfig());
        builder.ApplyConfiguration(new LanguageConfig());
        builder.ApplyConfiguration(new LanguageTextConfig());
        builder.ApplyConfiguration(new RoleDataScopeConfig());
        builder.ApplyConfiguration(new RoleDataScopeOrganizationUnitConfig());
        builder.ApplyConfiguration(new GdprRequestConfig());
        builder.ApplyConfiguration(new GdprInfoConfig());
        builder.ApplyConfiguration(new FileThumbnailConfig());
        builder.ApplyConfiguration(new FileShareLinkConfig());
        builder.ApplyConfiguration(new FileManagementFileConfig());
        builder.ApplyConfiguration(new ScheduledJobConfig());
        builder.ApplyConfiguration(new ScheduledJobExecutionConfig());
        builder.ApplyConfiguration(new DataDictionaryItemMetaConfig());
        builder.ApplyConfiguration(new NotificationBroadcastConfig());
        builder.ApplyConfiguration(new MenuConfig());
        builder.ApplyConfiguration(new TenantPackageConfig());
        builder.ApplyConfiguration(new TenantPackageMenuConfig());
        builder.ApplyConfiguration(new UserExcelFileConfig());
        builder.ApplyConfiguration(new OperationLogConfig());

        builder.Entity<IdentityUser>(b =>
        {
            b.HasIndex(u => new { u.TenantId, u.NormalizedUserName })
                .HasDatabaseName("UX_AbpUsers_TenantId_NormalizedUserName")
                .IsUnique();
            b.HasIndex(u => new { u.TenantId, u.NormalizedEmail })
                .HasDatabaseName(ActiveEmailIndex)
                .HasFilter("NOT \"IsDeleted\"")
                .IsUnique()
                .AreNullsDistinct(false);
        });
    }
}
