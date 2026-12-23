using System;

namespace AbpAdmin.DataDictionaries;

[AttributeUsage(AttributeTargets.Field)]
public class DictionaryTagAttribute : Attribute
{
    public DictionaryTagAttribute(string tagType)
    {
        TagType = tagType;
    }

    public string TagType { get; }
}
