using System;
using System.Collections.Generic;
using System.Linq;

namespace AbpAdmin.ClientErrors;

public sealed class ApprovedDataFieldSet
{
    private readonly HashSet<string> _approvedFields;

    public static ApprovedDataFieldSet Empty { get; } = new([]);

    public ApprovedDataFieldSet(IEnumerable<string> approvedFields)
    {
        if (approvedFields is null)
        {
            throw new ArgumentNullException(nameof(approvedFields));
        }

        _approvedFields = new HashSet<string>(
            approvedFields.Where(f => !string.IsNullOrEmpty(f)),
            ClientErrorDataKeys.Comparer);
        Fields = _approvedFields.OrderBy(f => f, ClientErrorDataKeys.Comparer).ToList();
    }

    public IReadOnlyList<string> Fields { get; }

    public bool IsApproved(string? key)
    {
        return !string.IsNullOrEmpty(key) && _approvedFields.Contains(key);
    }

    public IReadOnlyDictionary<string, object?> Filter(IReadOnlyDictionary<string, object?>? source)
    {
        if (source is null || source.Count == 0)
        {
            return new Dictionary<string, object?>();
        }

        var result = new Dictionary<string, object?>(ClientErrorDataKeys.Comparer);
        foreach (var kvp in source)
        {
            if (IsApproved(kvp.Key))
            {
                result[kvp.Key] = kvp.Value;
            }
        }
        return result;
    }

    public ApprovedDataFieldSet Union(ApprovedDataFieldSet other)
    {
        if (other is null)
        {
            throw new ArgumentNullException(nameof(other));
        }
        return new ApprovedDataFieldSet(_approvedFields.Concat(other._approvedFields));
    }
}
