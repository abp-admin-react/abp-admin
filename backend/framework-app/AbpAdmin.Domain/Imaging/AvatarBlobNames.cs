using System;
using System.Linq;

namespace AbpAdmin.Imaging;

public static class AvatarBlobNames
{
    public static string ForUser(Guid userId, string extension)
    {
        return $"{userId:N}{extension}";
    }

    public static string[] CandidateExtensions(AbpAdminImagingOptions options)
    {
        return options.AvatarAllowedExtensions
            .Select(ImageMimeTypes.NormalizeImageExtension)
            .Distinct()
            .ToArray();
    }
}
