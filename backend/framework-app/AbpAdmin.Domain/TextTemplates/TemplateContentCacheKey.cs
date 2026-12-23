using System;

namespace AbpAdmin.TextTemplates;

[Serializable]
public class TemplateContentCacheKey
{
    public Guid? TenantId { get; set; }

    public string Name { get; set; } = default!;

    public string? CultureName { get; set; }

    public string? Version { get; set; }

    public override string ToString()
    {
        return $"{TenantId?.ToString() ?? "host"}:{Name}:{CultureName ?? "-"}:v{Version ?? "legacy"}";
    }
}
