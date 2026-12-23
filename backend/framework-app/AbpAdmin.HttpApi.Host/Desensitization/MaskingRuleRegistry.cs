using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace AbpAdmin.Desensitization;

public sealed class MaskingRuleRegistry
{
    private readonly List<MaskingRule> _rules = new();

    public MaskingRuleRegistry Add<TDto>(Expression<Func<TDto, string?>> propertySelector, MaskedAttribute spec)
    {
        var propertyName = propertySelector.Body switch
        {
            MemberExpression { Member: PropertyInfo property } => property.Name,
            UnaryExpression { Operand: MemberExpression { Member: PropertyInfo property } } => property.Name,
            _ => throw new ArgumentException("属性选择器必须是成员表达式，如 x => x.PhoneNumber", nameof(propertySelector)),
        };

        _rules.Add(new MaskingRule(typeof(TDto), propertyName, spec));
        return this;
    }

    internal MaskedAttribute? Find(Type serializedType, string propertyName)
    {
        foreach (var rule in _rules)
        {
            if (rule.DtoType.IsAssignableFrom(serializedType)
                && string.Equals(rule.PropertyName, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return rule.Spec;
            }
        }

        return null;
    }
}

internal sealed record MaskingRule(Type DtoType, string PropertyName, MaskedAttribute Spec);
