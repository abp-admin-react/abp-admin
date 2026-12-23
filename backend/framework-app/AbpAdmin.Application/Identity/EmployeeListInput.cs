using System;
using System.Text.Json;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Validation;

namespace AbpAdmin.Identity;

internal static class EmployeeListInput
{
    internal static GridQueryInput From(IPagedAndSortedResultRequest input, string defaultSort, string? filter = null)
    {
        var page = new GridQueryInput
        {
            SkipCount = input.SkipCount, MaxResultCount = input.MaxResultCount, Keyword = filter
        };
        var sorting = string.IsNullOrWhiteSpace(input.Sorting) ? defaultSort : input.Sorting;
        foreach (var part in sorting.Split(','))
        {
            var terms = part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length is < 1 or > 2) throw new AbpValidationException("排序字段或方向无效。");
            page.Sort.Add(new GridSort
            {
                Field = JsonNamingPolicy.CamelCase.ConvertName(terms[0]),
                Direction = terms.Length == 2 ? terms[1].ToLowerInvariant() : "asc"
            });
        }
        return page;
    }
}
