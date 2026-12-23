using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace AbpAdmin.Localization;

public class Language : AuditedAggregateRoot<Guid>
{
    public virtual string CultureName { get; protected set; }

    public virtual string UiCultureName { get; protected set; }

    public virtual string DisplayName { get; set; }

    public virtual string? FlagIcon { get; set; }

    public virtual bool IsEnabled { get; set; }

    public virtual bool IsDefault { get; set; }

    protected Language()
    {
        CultureName = string.Empty;
        UiCultureName = string.Empty;
        DisplayName = string.Empty;
    }

    public Language(
        Guid id,
        string cultureName,
        string uiCultureName,
        string displayName,
        string? flagIcon = null,
        bool isEnabled = true,
        bool isDefault = false)
        : base(id)
    {
        CultureName = cultureName;
        UiCultureName = uiCultureName;
        DisplayName = displayName;
        FlagIcon = flagIcon;
        IsEnabled = isEnabled;
        IsDefault = isDefault;
    }
}
