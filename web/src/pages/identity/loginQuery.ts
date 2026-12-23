import type { GridQuery } from '@/abp/gridQuery';

export function scopeLoginQuery(
  input: GridQuery,
  field: 'userId' | 'userName',
  value?: string,
): GridQuery {
  if (!value) return input;
  return {
    ...input,
    filters: [
      { field, join: 'and', conditions: [{ op: 'eq', value }] },
      ...input.filters,
    ],
  };
}
