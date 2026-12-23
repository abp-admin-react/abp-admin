using AbpAdmin.Files;
using EasyAbp.FileManagement.Containers;
using EasyAbp.FileManagement.Files;
using EasyAbp.FileManagement.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.BlobStoring;

namespace AbpAdmin.ModuleConfigurators;

internal static class FileManagementConfigurator
{
    public static void ConfigureFileManagement(this IServiceCollection services, IConfiguration configuration)
    {
        var fileManagementSection = configuration.GetSection(AbpAdminFileManagementOptions.SectionName);
        var fileManagementOptions = fileManagementSection.Get<AbpAdminFileManagementOptions>() ?? new AbpAdminFileManagementOptions();
        services.Configure<AbpAdminFileManagementOptions>(fileManagementSection);

        services.Configure<FileManagementOptions>(options =>
        {
            options.DefaultFileDownloadProviderType = typeof(LocalFileDownloadProvider);
            options.Containers.Configure<AdminFileManagementContainer>(container =>
            {
                container.FileContainerType = FileContainerType.Private;
                container.AbpBlobContainerName = BlobContainerNameAttribute.GetContainerName<AdminFileBlobContainer>();
                container.AbpBlobDirectorySeparator = "/";
                container.RetainUnusedBlobs = false;
                container.EnableAutoRename = true;
                container.MaxByteSizeForEachFile = fileManagementOptions.MaxByteSizeForEachFile;
                container.MaxByteSizeForEachUpload = fileManagementOptions.MaxByteSizeForEachUpload;
                container.MaxFileQuantityForEachUpload = fileManagementOptions.MaxFileQuantityForEachUpload;
                container.AllowOnlyConfiguredFileExtensions = fileManagementOptions.AllowOnlyConfiguredFileExtensions;
                container.GetDownloadInfoTimesLimitEachUserPerMinute = fileManagementOptions.GetDownloadInfoTimesLimitEachUserPerMinute;
                foreach (var ext in fileManagementOptions.AllowedFileExtensions)
                {
                    container.FileExtensionsConfiguration[ext] = true;
                }
            });
        });
    }
}
