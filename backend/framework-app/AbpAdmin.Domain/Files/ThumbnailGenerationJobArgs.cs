using System;

namespace AbpAdmin.Files;

[Serializable]
public class ThumbnailGenerationJobArgs
{
    public Guid? TenantId { get; set; }

    public Guid FileId { get; set; }

    public string FileName { get; set; } = default!;
}
