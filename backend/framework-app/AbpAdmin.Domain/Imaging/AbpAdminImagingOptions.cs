using System;
using System.Collections.Generic;

namespace AbpAdmin.Imaging;

public class AbpAdminImagingOptions
{
    public const string SectionName = "Imaging";

    public List<string> AvatarAllowedExtensions { get; set; } = [".jpg", ".jpeg", ".png"];

    public long AvatarMaxByteSize { get; set; } = 5 * 1024 * 1024;

    public uint AvatarSize { get; set; } = 256;

    public uint ThumbnailMaxWidth { get; set; } = 256;

    public uint ThumbnailMaxHeight { get; set; } = 256;

    public int MaxDegreeOfParallelism { get; set; } = Math.Max(1, Environment.ProcessorCount / 2);

    public TimeSpan ProcessTimeout { get; set; } = TimeSpan.FromSeconds(15);

    public long MaxPixelCount { get; set; } = 40_000_000;

    public List<string> ThumbnailSourceExtensions { get; set; } = [".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"];
}
