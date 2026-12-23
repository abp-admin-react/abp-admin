using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace AbpAdmin.Linq.DynamicQueryable;

public static class ObjectQueryableExtensions
{
    private static Expression<Func<T, bool>> BuildPredicate<T>(
        IReadOnlyList<DynamicCondition> conditions, IReadOnlyCollection<string> allowedFields,
        Func<string, Expression<Func<T, bool>>?>? guardForField)
    {
        if (conditions.Count == 0)
        {
            throw new ArgumentException("条件组不能为空（空集合请直接返回原查询，见 DynamicQuery）。", nameof(conditions));
        }

        EnsureFieldsAllowed(conditions, allowedFields);

        var parameter = Expression.Parameter(typeof(T), "x");
        Expression? body = null;

        foreach (var condition in conditions)
        {
            var comparison = BuildComparison(parameter, condition);
            if (guardForField?.Invoke(condition.Field) is { } guard)
                comparison = Expression.AndAlso(Expression.Invoke(guard, parameter), comparison);
            body = body == null
                ? comparison
                : condition.Logic == DynamicLogic.Or
                    ? Expression.OrElse(body, comparison)
                    : Expression.AndAlso(body, comparison);
        }

        return Expression.Lambda<Func<T, bool>>(body!, parameter);
    }

    private static void EnsureFieldsAllowed(
        IReadOnlyList<DynamicCondition> conditions, IReadOnlyCollection<string> allowedFields)
    {
        if (allowedFields.Count == 0)
        {
            throw new ArgumentException("字段白名单不能为空（无字段可筛时不应进入动态查询）。", nameof(allowedFields));
        }

        foreach (var condition in conditions)
        {
            if (!allowedFields.Contains(condition.Field))
            {
                throw new ArgumentException(
                    $"查询字段 {condition.Field} 不在白名单内（允许：{string.Join(", ", allowedFields)}）。",
                    nameof(conditions));
            }
        }
    }

    public static IQueryable<T> DynamicQuery<T>(
        this IQueryable<T> queryable,
        IReadOnlyList<DynamicCondition> conditions,
        IReadOnlyCollection<string> allowedFields) =>
        queryable.DynamicQuery(conditions, allowedFields, null);

    public static IQueryable<T> DynamicQuery<T>(
        this IQueryable<T> queryable,
        IReadOnlyList<DynamicCondition> conditions,
        IReadOnlyCollection<string> allowedFields,
        Func<string, Expression<Func<T, bool>>?>? guardForField)
    {
        if (conditions.Count == 0)
        {
            return queryable;
        }

        return queryable.Where(BuildPredicate(conditions, allowedFields, guardForField));
    }

    private static Expression BuildComparison(Expression parameter, DynamicCondition condition)
    {
        var member = Expression.PropertyOrField(parameter, condition.Field);
        var propertyType = member.Type;

        switch (condition.Comparison)
        {
            case DynamicComparison.NotEqual:
                return Expression.NotEqual(member, ConvertValue(condition.Value, propertyType));

            case DynamicComparison.LessThan:
                return BuildOrderedComparison(condition, member, propertyType, Expression.LessThan, Expression.LessThan, Expression.LessThan);
            case DynamicComparison.LessThanOrEqual:
                return BuildOrderedComparison(condition, member, propertyType, Expression.LessThanOrEqual, Expression.LessThanOrEqual, Expression.LessThanOrEqual);
            case DynamicComparison.GreaterThan:
                return BuildOrderedComparison(condition, member, propertyType, Expression.GreaterThan, Expression.GreaterThan, Expression.GreaterThan);
            case DynamicComparison.GreaterThanOrEqual:
                return BuildOrderedComparison(condition, member, propertyType, Expression.GreaterThanOrEqual, Expression.GreaterThanOrEqual, Expression.GreaterThanOrEqual);

            case DynamicComparison.StartsWith:
                return Expression.Call(member, StringStartsWithMethod, ConvertValue(condition.Value, typeof(string)));
            case DynamicComparison.NotStartsWith:
                return Expression.Not(Expression.Call(member, StringStartsWithMethod, ConvertValue(condition.Value, typeof(string))));
            case DynamicComparison.EndsWith:
                return Expression.Call(member, StringEndsWithMethod, ConvertValue(condition.Value, typeof(string)));
            case DynamicComparison.NotEndsWith:
                return Expression.Not(Expression.Call(member, StringEndsWithMethod, ConvertValue(condition.Value, typeof(string))));
            case DynamicComparison.Contains:
                return Expression.Call(member, StringContainsMethod, ConvertValue(condition.Value, typeof(string)));
            case DynamicComparison.NotContains:
                return Expression.Not(Expression.Call(member, StringContainsMethod, ConvertValue(condition.Value, typeof(string))));

            case DynamicComparison.Null:
                return Expression.Equal(member, Expression.Constant(GetDefaultValue(propertyType), propertyType));
            case DynamicComparison.NotNull:
                return Expression.NotEqual(member, Expression.Constant(GetDefaultValue(propertyType), propertyType));

            default:
            case DynamicComparison.Equal:
                return Expression.Equal(member, ConvertValue(condition.Value, propertyType));
        }
    }

    private static readonly MethodInfo StringStartsWithMethod =
        typeof(string).GetMethod(nameof(string.StartsWith), new[] { typeof(string) })!;
    private static readonly MethodInfo StringEndsWithMethod =
        typeof(string).GetMethod(nameof(string.EndsWith), new[] { typeof(string) })!;
    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;

    private static Expression BuildOrderedComparison(
        DynamicCondition condition,
        MemberExpression member,
        Type propertyType,
        Func<MemberExpression, ConstantExpression, BinaryExpression> direct,
        Func<MethodCallExpression, ConstantExpression, BinaryExpression> compareTo,
        Func<MemberExpression, Expression, BinaryExpression> lifted)
    {
        if (propertyType == typeof(string))
        {
            return compareTo(
                Expression.Call(member, StringCompareToMethod, Expression.Constant(condition.Value ?? string.Empty)),
                Expression.Constant(0));
        }

        if (Nullable.GetUnderlyingType(propertyType) is { } underlyingType)
        {
            var hasValue = Expression.Property(member, nameof(Nullable<int>.HasValue));
            var value = Expression.Property(member, nameof(Nullable<int>.Value));

            return Expression.AndAlso(
                hasValue,
                lifted(value, ConvertValue(condition.Value, underlyingType)));
        }

        return direct(member, ConvertValue(condition.Value, propertyType));
    }

    private static readonly MethodInfo StringCompareToMethod =
        typeof(string).GetMethod("CompareTo", new[] { typeof(string) })!;

    private static ConstantExpression ConvertValue(string? rawValue, Type propertyType)
    {
        var targetType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        object? typedValue;

        if (rawValue == null)
        {
            typedValue = targetType.IsValueType ? Activator.CreateInstance(targetType) : null;
        }
        else if (targetType.IsEnum)
        {
            typedValue = Enum.Parse(targetType, rawValue, ignoreCase: true);
        }
        else if (targetType == typeof(Guid))
        {
            typedValue = Guid.Parse(rawValue);
        }
        else if (targetType == typeof(string))
        {
            typedValue = rawValue;
        }
        else
        {
            typedValue = Convert.ChangeType(rawValue, targetType, CultureInfo.InvariantCulture);
        }

        return Expression.Constant(typedValue, propertyType);
    }

    private static object? GetDefaultValue(Type type)
    {
        if (Nullable.GetUnderlyingType(type) != null || !type.IsValueType)
        {
            return null;
        }

        return Activator.CreateInstance(type);
    }
}
