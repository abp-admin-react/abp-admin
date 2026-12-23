using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Localization;

public class LanguageText : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual string ResourceName { get; protected set; }

    public virtual string CultureName { get; protected set; }

    public virtual string Name { get; protected set; }

    public virtual string Value { get; protected set; }

    protected LanguageText()
    {
        ResourceName = string.Empty;
        CultureName = string.Empty;
        Name = string.Empty;
        Value = string.Empty;
    }

    public LanguageText(
        Guid id,
        Guid? tenantId,
        string resourceName,
        string cultureName,
        string name,
        string value)
        : base(id)
    {
        TenantId = tenantId;
        ResourceName = resourceName;
        CultureName = cultureName;
        Name = name;
        Value = value;
    }

    public virtual void SetValue(string value)
    {
        Value = Check.NotNull(value, nameof(value));
    }
}
