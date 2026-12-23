import type { ProColumns } from '@ant-design/pro-components';
import type { TableColumnsType } from 'antd';
import type { GridCondition, GridQuery } from '@/abp/gridQuery';
import { parseApiDate } from '@/utils/time';
import type { ColumnKind, FilterColumn } from './validation';

export type Filters = GridQuery['filters'];

export type SearchOptions<T = unknown> = {
  name: string;
  columns: readonly ProColumns<T>[] | TableColumnsType<T>;
  kinds?: Record<string, ColumnKind>;
  choices?: Record<string, Record<string, string>>;
  initialFilters?: Filters;
  search?: { label?: string; placeholder?: string; enterButton?: string };
};

export function filterFields<T>({
  columns,
  kinds,
  choices: labels,
}: SearchOptions<T>): FilterColumn[] {
  return columns.flatMap((c) => {
    if (
      !('dataIndex' in c) ||
      !c.dataIndex ||
      c.hidden ||
      ('hideInTable' in c && c.hideInTable && c.search !== true) ||
      ('valueType' in c && c.valueType === 'option') ||
      ('search' in c && c.search === false)
    )
      return [];
    const path = Array.isArray(c.dataIndex)
      ? c.dataIndex.join('.')
      : String(c.dataIndex);
    const field = String(c.key ?? path);
    const valueType = 'valueType' in c ? c.valueType : undefined;
    const kind =
      kinds?.[field] ??
      kinds?.[path] ??
      (valueType === 'dateTime' || valueType === 'date' ? 'date' : 'text');
    const valueEnum = 'valueEnum' in c ? c.valueEnum : undefined;
    const entries =
      valueEnum instanceof Map
        ? [...valueEnum]
        : Object.entries(valueEnum ?? {});
    const choices = entries.length
      ? Object.fromEntries(
          entries.map(([key, value]) => [key, String(value?.text ?? value)]),
        )
      : kind === 'boolean'
        ? { true: '是', false: '否' }
        : undefined;
    const formLabel =
      'formItemProps' in c && typeof c.formItemProps === 'object'
        ? c.formItemProps?.label
        : undefined;
    const label = typeof formLabel === 'string' ? formLabel : c.title;
    return [
      {
        field,
        label: typeof label === 'string' ? label : path,
        kind,
        choices: labels?.[field] ?? choices,
      },
    ];
  });
}

export function operators({
  kind,
  choices,
}: FilterColumn): GridCondition['op'][] {
  if (choices) return ['eq'];
  if (kind === 'date' || kind === 'decimal' || kind === 'number')
    return ['eq', 'gt', 'gte', 'lt', 'lte', 'between', 'ne'];
  if (kind === 'uuid' || kind === 'identifier') return ['eq', 'ne'];
  return ['contains', 'eq', 'startsWith', 'endsWith', 'notContains', 'ne'];
}

export const operationLabels: Record<GridCondition['op'], string> = {
  contains: '包含',
  notContains: '不包含',
  startsWith: '开头是',
  endsWith: '结尾是',
  eq: '等于',
  ne: '不等于',
  gt: '大于',
  gte: '大于等于',
  lt: '小于',
  lte: '小于等于',
  between: '介于',
};

export function formatUtc(value?: string | null) {
  const parsed = parseApiDate(value);
  return parsed ? parsed.toISOString().slice(0, 19).replace('T', ' ') : '—';
}
