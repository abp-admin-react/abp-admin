using AbpAdmin.Imaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.Imaging;

namespace AbpAdmin.ModuleConfigurators;

internal static class ImagingConfigurator
{
    public static void ConfigureImaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SkiaSharpCompressOptions>(options =>
        {
            options.Quality = configuration.GetValue<int?>("Imaging:CompressQuality") ?? 80;
        });

        services.Configure<SkiaSharpResizerOptions>(options =>
        {
            options.Quality = configuration.GetValue<int?>("Imaging:ResizeQuality") ?? 80;
        });

        services.Configure<ImageResizeOptions>(options =>
        {
            options.DefaultResizeMode = ImageResizeMode.Max;
        });

        services.Replace(ServiceDescriptor.Transient<IImageResizerContributor, SafeSkiaSharpImageResizerContributor>());
        services.Replace(ServiceDescriptor.Transient<IImageCompressorContributor, SafeSkiaSharpImageCompressorContributor>());

        services.Configure<Imaging.AbpAdminImagingOptions>(configuration.GetSection(Imaging.AbpAdminImagingOptions.SectionName));
    }
}
