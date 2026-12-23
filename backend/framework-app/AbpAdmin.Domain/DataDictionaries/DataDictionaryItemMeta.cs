using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.DataDictionaries;

public class DataDictionaryItemMeta : AuditedEntity<Guid>, IMultiTenant
{
    public virtual Guid? TenantId { get; protected set; }

    public virtual string DictionaryCode { get; protected set; } = default!;

    public virtual string ItemCode { get; protected set; } = default!;

    public virtual string? TagType { get; protected set; }

    public virtual int Order { get; protected set; }

    protected DataDictionaryItemMeta()
    {
    }

    public DataDictionaryItemMeta(
        Guid id,
        Guid? tenantId,
        string dictionaryCode,
        string itemCode,
        string? tagType,
        int order)
        : base(id)
    {
        TenantId = tenantId;
        DictionaryCode = Check.NotNullOrWhiteSpace(dictionaryCode, nameof(dictionaryCode), DataDictionaryItemMetaConsts.MaxDictionaryCodeLength);
        ItemCode = Check.NotNullOrWhiteSpace(itemCode, nameof(itemCode), DataDictionaryItemMetaConsts.MaxItemCodeLength);
        TagType = tagType == null ? null : Check.Length(tagType, nameof(tagType), DataDictionaryItemMetaConsts.MaxTagTypeLength);
        Order = order;
    }

    public virtual void Update(string? tagType, int order)
    {
        TagType = tagType == null ? null : Check.Length(tagType, nameof(tagType), DataDictionaryItemMetaConsts.MaxTagTypeLength);
        Order = order;
    }
}
