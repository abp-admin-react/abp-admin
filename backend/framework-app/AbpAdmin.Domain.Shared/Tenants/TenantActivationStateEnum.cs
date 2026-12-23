using System.ComponentModel;
using AbpAdmin.DataDictionaries;

namespace AbpAdmin.Tenants;

[Description("租户激活状态")]
public enum TenantActivationStateEnum : byte
{
    [Description("激活")]
    [DictionaryTag(DataDictionaryTagTypes.Green)]
    Active = 0,

    [Description("限时激活")]
    [DictionaryTag(DataDictionaryTagTypes.Orange)]
    ActiveWithLimitedTime = 1,

    [Description("已停用")]
    [DictionaryTag(DataDictionaryTagTypes.Red)]
    Passive = 2
}
