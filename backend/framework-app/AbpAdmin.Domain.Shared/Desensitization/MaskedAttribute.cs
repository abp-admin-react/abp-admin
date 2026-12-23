using System;

namespace AbpAdmin.Desensitization;

[AttributeUsage(AttributeTargets.Property)]
public sealed class MaskedAttribute : Attribute
{
    public MaskedAttribute(MaskKindEnum kind = MaskKindEnum.Custom)
    {
        Kind = kind;
    }

    public MaskKindEnum Kind { get; }

    public int PrefixKeep { get; init; }

    public int SuffixKeep { get; init; }

    public string Replacer { get; init; } = "*";

    public string? Pattern { get; init; }

    public string RegexReplacer { get; init; } = "******";

    public string? PlaintextPermission { get; init; }
}
