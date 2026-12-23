using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Volo.Abp.Application.Dtos;

namespace AbpAdmin.Grids;

internal static class GridSnapshotExtensions
{
    internal static PagedResultDto<T> ReadSnapshot<T, TKey>(this GridQueryDefinition<T> grid,
        IEnumerable<T> rows, GridQueryInput input, string defaultField,
        Expression<Func<T, TKey>> stableKey, bool defaultDescending = false)
    {
        var matches = grid.Filter(rows.AsQueryable(), input).ToList();
        var ordered = grid.OrderBy(matches.AsQueryable(), input, defaultField, defaultDescending, stableKey);
        return new(matches.Count, ordered.Skip(input.SkipCount).Take(input.MaxResultCount).ToList());
    }
}
