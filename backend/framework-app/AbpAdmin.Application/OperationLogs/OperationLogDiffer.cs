using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AbpAdmin.Desensitization;

namespace AbpAdmin.OperationLogs;

public static class OperationLogDiffer
{
    private const int MaxValueLength = 128;

    public static string? Diff(object? oldValue, object? newValue)
    {
        if (ReferenceEquals(oldValue, newValue))
        {
            return null;
        }

        var targetType = (newValue ?? oldValue)!.GetType();

        if (IsComparableType(targetType))
        {
            var oldScalar = FormatValue(oldValue);
            var newScalar = FormatValue(newValue);
            return string.Equals(oldScalar ?? "", newScalar ?? "", StringComparison.Ordinal)
                ? null
                : $"{Truncate(oldScalar)} → {Truncate(newScalar)}";
        }

        var changes = targetType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && IsComparableType(p.PropertyType))
            .Select(p => new
            {
                Name = GetDisplayName(p),
                Old = oldValue == null ? null : SafeGet(oldValue, p.Name),
                New = newValue == null ? null : SafeGet(newValue, p.Name),
            })
            .Where(x => !string.Equals(x.Old ?? "", x.New ?? "", StringComparison.Ordinal))
            .Select(x => $"【{x.Name}】{Truncate(x.Old)} → {Truncate(x.New)}")
            .ToList();

        return changes.Count == 0 ? null : string.Join("；", changes);
    }

    private static string? GetDisplayName(PropertyInfo property)
    {
        return property.GetCustomAttribute<OperationLogFieldAttribute>()?.DisplayName ?? property.Name;
    }

    private static string? SafeGet(object instance, string propertyName)
    {
        try
        {
            var property = instance.GetType().GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property == null)
            {
                return null;
            }

            var value = FormatValue(property.GetValue(instance));
            var maskSpec = property.GetCustomAttribute<MaskedAttribute>();
            return maskSpec == null || value == null ? value : StringMasker.Mask(value, maskSpec);
        }
        catch
        {
            return null;
        }
    }

    internal static string? FormatValue(object? value)
    {
        return value switch
        {
            null => null,
            string s => s,
            bool b => b ? "是" : "否",
            DateTime time => time.ToString("yyyy-MM-dd HH:mm:ss"),
            DateTimeOffset offset => offset.ToString("yyyy-MM-dd HH:mm:ss"),
            IEnumerable enumerable and not string => FormatEnumerable(enumerable),
            _ when IsComparableType(value.GetType()) => value.ToString(),
            _ => null,
        };
    }

    private static string FormatEnumerable(IEnumerable enumerable)
    {
        const int maxItems = 20;
        var items = enumerable.Cast<object?>()
            .Take(maxItems + 1)
            .Select(item => item == null || !IsComparableType(item.GetType()) ? item?.ToString() : FormatValue(item))
            .ToList();

        var suffix = items.Count > maxItems ? "…" : "";
        return string.Join(",", items.Take(maxItems)) + suffix;
    }

    private static string Truncate(string? value)
    {
        const string ellipsis = "…";
        if (value == null)
        {
            return "(空)";
        }

        return value.Length <= MaxValueLength ? value : value[..(MaxValueLength - 1)] + ellipsis;
    }

    private static bool IsComparableType(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying.IsPrimitive
               || underlying == typeof(string)
               || underlying == typeof(decimal)
               || underlying == typeof(DateTime)
               || underlying == typeof(DateTimeOffset)
               || underlying == typeof(TimeSpan)
               || underlying == typeof(Guid)
               || underlying.IsEnum;
    }
}
