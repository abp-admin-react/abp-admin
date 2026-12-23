import type { SearchOptions } from './fields';
import {
  type KeywordField,
  matches,
  matchesKeyword,
  valueAt,
} from './localValues';
import { useSearch } from './useSearch';

export function useLocalRows<T>(
  rows: readonly T[] | null | undefined,
  options: Pick<SearchOptions<T>, 'name' | 'kinds' | 'choices'> & {
    keywordFields: KeywordField<T>[];
    columns?: SearchOptions<T>['columns'];
    recordId?: React.Key;
  },
) {
  const { keyword, filters, fields, searchBox } = useSearch<T>(
    { ...options, columns: options.columns ?? [] },
    options.recordId,
  );
  if (!keyword && !filters.length) {
    return {
      dataSource: rows ?? [],
      searchBox:
        !options.columns && (rows?.length ?? 0) <= 10 ? null : searchBox,
    };
  }
  const rules = filters.map(({ field, join, conditions }) => {
    const column = fields.find((f) => f.field === field);
    return (row: T) => {
      const value = valueAt(row, field);
      return (
        !!column &&
        conditions[join === 'and' ? 'every' : 'some']((condition) =>
          matches(value, condition, column.kind),
        )
      );
    };
  });
  return {
    dataSource: (rows ?? []).filter(
      (row) =>
        (!keyword || matchesKeyword(row, options.keywordFields, keyword)) &&
        rules.every((match) => match(row)),
    ),
    searchBox,
  };
}
