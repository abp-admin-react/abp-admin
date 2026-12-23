using System;
using AbpAdmin.Biz.Template.Client;
using AbpAdmin.Biz.Template.Configuration;
using AbpAdmin.Biz.Template.Data;
using AbpAdmin.Biz.Template.Localization;
using AbpAdmin.Data;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Localization;
using Volo.Abp.Mapperly;
using Volo.Abp.Modularity;
using Volo.Abp.VirtualFileSystem;

namespace AbpAdmin.Biz.Template;

[DependsOn(
    typeof(AbpAdminEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAuthorizationModule),
    typeof(AbpLocalizationModule),
    typeof(AbpMapperlyModule)
)]
public class AbpAdminBizTemplateModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var hostConfiguration = context.Services.GetConfiguration();
        var moduleBaseline = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("Configuration/BizTemplate.json", optional: false, reloadOnChange: false)
            .Build();

        if (!moduleBaseline.GetSection(BizTemplateOptions.SectionName).Exists())
        {
            throw new InvalidOperationException(
                $"Configuration/BizTemplate.json 缺少根节 \"{BizTemplateOptions.SectionName}\"：" +
                "复制模块改名时，JSON 根节名必须与 BizTemplateOptions.SectionName 同步替换词根。");
        }

        void BindBizTemplateOptions(BizTemplateOptions options)
        {
            moduleBaseline.GetSection(BizTemplateOptions.SectionName).Bind(options);
            hostConfiguration.GetSection(BizTemplateOptions.SectionName).Bind(options);
        }

        context.Services.Configure<BizTemplateOptions>(BindBizTemplateOptions);

        var bizTemplateOptions = new BizTemplateOptions();
        BindBizTemplateOptions(bizTemplateOptions);
        var hostEnvironment = context.Services.GetSingletonInstance<IAbpHostEnvironment>();
        BizTemplateClientErrorSampleGuard.EnsureCanEnable(
            bizTemplateOptions.EnableClientErrorSample,
            hostEnvironment);

        Configure<MvcOptions>(mvc =>
        {
            mvc.Conventions.Add(
                new BizProjectClientControllerConvention(bizTemplateOptions.EnableClientErrorSample));
        });

        context.Services.AddAbpDbContext<BizTemplateDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<BizTemplateDbContext>(contextOptions =>
            {
                contextOptions.UseNpgsql(npgsql =>
                {
                    npgsql.MigrationsHistoryTable(BizTemplateConsts.SchemaHistoryTable);
                });
            });
        });

        context.Services.AddTransient<IAbpAdminDbSchemaMigrator, BizTemplateDbSchemaMigrator>();

        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(AbpAdminBizTemplateModule).Assembly);
        });

        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<BizTemplateResource>("en")
                .AddVirtualJson("/Localization/BizTemplate");

            options.Resources
                .Add<BizTemplateClientResource>("en")
                .AddVirtualJson("/Localization/BizTemplateClient");

            options.Resources
                .Get<EasyAbp.Abp.SettingUi.Localization.SettingUiResource>()
                .AddVirtualJson("/Localization/BizTemplate");
        });

        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<AbpAdminBizTemplateModule>();
        });
    }
}
