import type { ActionType, ProColumns } from '@ant-design/pro-components';
import { Alert, Button, Spin } from 'antd';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import type { GridQuery } from '@/abp/gridQuery';
import type { PagedResult } from '@/abp/types';
import type { SearchOptions } from './fields';
import { useListHistory } from './listHistory';
import { useSearch } from './useSearch';
import { serverHint } from './validation';

export const listDefaults = {
  search: false,
  options: false,
  toolBarRender: false,
  cardProps: false,
  size: 'middle',
  scroll: { x: 'max-content' },
  pagination: {
    defaultPageSize: 20,
    hideOnSinglePage: true,
    showSizeChanger: true,
  },
} as const;

export type PageQuery<T> = (
  input: GridQuery,
  signal: AbortSignal,
  scope?: string,
) => Promise<PagedResult<T>>;

export function useProQuery<T>(
  query: PageQuery<T>,
  options: Omit<SearchOptions<T>, 'columns'> & {
    columns: readonly ProColumns<T>[];
    remember?: boolean;
    detailId?: string;
    restoreDetail?: (id: string, page: T[]) => void;
    recordId?: string;
    scope?: string;
    enabled?: boolean;
    onQueryChange?: (query?: GridQuery) => void;
  },
) {
  const { recordId, scope = recordId, enabled = true, onQueryChange } = options;
  const history = useListHistory(
    options.remember ? options.name : undefined,
    scope,
    options.detailId,
  );
  const initial = history.saved?.query;
  const { keyword, filters, fields, searchBox } = useSearch(
    options,
    recordId,
    initial && { keyword: initial.keyword ?? '', filters: initial.filters },
  );
  const restored = useMemo(() => {
    if (!initial) return undefined;
    return {
      pagination: {
        ...listDefaults.pagination,
        defaultCurrent: 1 + initial.skipCount / initial.maxResultCount,
        defaultPageSize: initial.maxResultCount,
      },
      columns: options.columns.map((column) => {
        if (!column.sorter) return column;
        const field =
          typeof column.sorter === 'string'
            ? column.sorter
            : Array.isArray(column.dataIndex)
              ? column.dataIndex.join('.')
              : String(column.dataIndex);
        const sort = initial.sort.find((s) => s.field === field);
        return {
          ...column,
          defaultSortOrder: sort
            ? sort.direction === 'asc'
              ? 'ascend'
              : 'descend'
            : null,
        } as ProColumns<T>;
      }),
    };
  }, [initial, options.columns]);
  const actionRef = useRef<ActionType>(undefined);
  const active = useRef<AbortController>(undefined);
  const [error, setError] = useState<string>();
  const [resultScope, setResultScope] = useState(scope);
  const invalidate = useCallback(() => {
    active.current?.abort();
    onQueryChange?.();
  }, [onQueryChange]);
  const refresh = useCallback(() => {
    invalidate();
    return actionRef.current?.reload();
  }, [invalidate]);
  // 外部约束：ProTable 只比较四层参数。修改风险：将筛选条件嵌套得更深会导致改值后列表不刷新。
  const params = useMemo(
    () => ({
      keyword,
      filterKey: JSON.stringify(filters),
      scope,
      enabled,
    }),
    [keyword, filters, scope, enabled],
  );
  useEffect(() => {
    onQueryChange?.();
    if (!enabled) setError(undefined);
    return () => active.current?.abort();
  }, [params, enabled, onQueryChange]);

  const request = async (
    { current = 1, pageSize = 20 }: { current?: number; pageSize?: number },
    sort: Record<string, 'ascend' | 'descend' | null>,
  ) => {
    invalidate();
    if (!enabled) return { data: [], total: 0, success: true };
    const controller = new AbortController();
    active.current = controller;
    const order = Object.entries(sort).filter(([, direction]) => direction);
    if (order.length > 1) {
      const priority = new Map<string, number>();
      for (const column of options.columns) {
        if ('dataIndex' in column && typeof column.sorter === 'object') {
          const field = Array.isArray(column.dataIndex)
            ? column.dataIndex.join('.')
            : String(column.dataIndex);
          priority.set(field, column.sorter.multiple ?? 0);
        }
      }
      order.sort(([a], [b]) => (priority.get(b) ?? 0) - (priority.get(a) ?? 0));
    }
    const input: GridQuery = {
      skipCount: (current - 1) * pageSize,
      maxResultCount: pageSize,
      ...(keyword ? { keyword } : {}),
      filters,
      sort: order.map(([field, order]) => ({
        field,
        direction: order === 'ascend' ? 'asc' : 'desc',
      })),
    };
    try {
      const { items, totalCount } =
        scope === undefined
          ? await query(input, controller.signal)
          : await query(input, controller.signal, scope);
      if (controller.signal.aborted) return { success: false };
      setError(undefined);
      if (current > 1 && input.skipCount >= totalCount) {
        actionRef.current?.setPageInfo?.({
          current: Math.max(1, Math.ceil(totalCount / pageSize)),
        });
        return { success: false };
      }
      const detailId = history.loaded(input);
      if (detailId) options.restoreDetail?.(detailId, items);
      setResultScope(scope);
      onQueryChange?.(input);
      return { data: items, total: totalCount, success: true };
    } catch (cause) {
      if (!controller.signal.aborted)
        setError(serverHint(cause, fields) ?? '加载失败，请重试。');
      return { success: false };
    }
  };
  const tableViewRender =
    !enabled || error || resultScope !== scope
      ? () => {
          if (!enabled) return null;
          if (!error) return <Spin />;
          return (
            <Alert
              type="error"
              showIcon
              title={error}
              action={
                <Button size="small" onClick={refresh}>
                  重试
                </Button>
              }
            />
          );
        }
      : undefined;
  return {
    queryProps: {
      actionRef,
      params,
      request,
      tableViewRender,
      onChange: invalidate,
      ...(history.onRow && { onRow: history.onRow }),
      ...restored,
    },
    refresh,
    error,
    searchBox,
  };
}
