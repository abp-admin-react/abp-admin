import { history, request } from '@umijs/max';
import { LOGIN_RETRY_PATH } from '@/utils/redirect';
import type { PagedResult } from './types';

type GridFilterOperation =
  | 'eq'
  | 'ne'
  | 'contains'
  | 'notContains'
  | 'startsWith'
  | 'endsWith'
  | 'gt'
  | 'gte'
  | 'lt'
  | 'lte'
  | 'between';

export interface GridCondition {
  op: GridFilterOperation;
  value: string;
  valueTo?: string | null;
}

export interface GridQuery {
  skipCount: number;
  maxResultCount: number;
  keyword?: string | null;
  filters: { field: string; join: 'and' | 'or'; conditions: GridCondition[] }[];
  sort: { field: string; direction: 'asc' | 'desc' }[];
}

export function withGridScope(
  input: GridQuery,
  scope: Record<string, string | undefined>,
): GridQuery {
  const filters = [...input.filters];
  for (const [field, value] of Object.entries(scope)) {
    if (value) {
      filters.push({
        field,
        join: 'and',
        conditions: [{ op: 'eq', value: String(value) }],
      });
    }
  }
  return { ...input, filters };
}

export async function postGridQuery<
  T,
  Result extends PagedResult<T> = PagedResult<T>,
>(url: string, input: GridQuery, signal: AbortSignal) {
  try {
    return await request<Result>(url, {
      method: 'POST',
      data: input,
      signal,
      skipErrorHandler: true,
    });
  } catch (error) {
    if (
      !signal.aborted &&
      (error as { response?: { status?: number } } | null)?.response?.status ===
        401
    ) {
      history.replace(LOGIN_RETRY_PATH);
    }
    throw error;
  }
}
