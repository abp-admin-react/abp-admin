using System.Collections.Generic;

namespace AbpAdmin.Imaging;

public static class ImageMimeTypes
{
    private static readonly IReadOnlyDictionary<string, string> MimeByExtension = new Dictionary<string, string>
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".bmp"] = "image/bmp",
    };

    public static string? GetMimeType(string extension)
    {
        return MimeByExtension.GetValueOrDefault(FileSignaturesImageContentValidator.NormalizeExtension(extension));
    }

    public static string NormalizeImageExtension(string extension)
    {
        var normalized = FileSignaturesImageContentValidator.NormalizeExtension(extension);
        return normalized == ".jpeg" ? ".jpg" : normalized;
    }
}
