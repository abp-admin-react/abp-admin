using System.ComponentModel;
using AbpAdmin.DataDictionaries;

namespace AbpAdmin.Files;

[Description("文件缩略图状态")]
public enum FileThumbnailStateEnum : byte
{
    [Description("待处理")]
    [DictionaryTag(DataDictionaryTagTypes.Processing)]
    Pending = 0,

    [Description("完成")]
    [DictionaryTag(DataDictionaryTagTypes.Success)]
    Done = 1,

    [Description("不支持")]
    [DictionaryTag(DataDictionaryTagTypes.Warning)]
    Unsupported = 2,

    [Description("失败")]
    [DictionaryTag(DataDictionaryTagTypes.Error)]
    Failed = 3
}
