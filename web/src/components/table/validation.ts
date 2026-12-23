import type { GridQuery } from '@/abp/gridQuery';
import { uuidPattern } from '@/utils/uuid';

export type ColumnKind =
  | 'text'
  | 'identifier'
  | 'uuid'
  | 'number'
  | 'decimal'
  | 'date'
  | 'boolean';

export interface FilterColumn {
  field: string;
  label?: string;
  choices?: Record<string, string>;
  kind?: ColumnKind;
}

function lookup(columns: FilterColumn[], field: string) {
  return columns.find((col) => col.field === field);
}

const hints: Partial<Record<ColumnKind, string>> = {
  uuid: '请输入完整的 UUID，格式为 8-4-4-4-12 位十六进制字符。',
  decimal: '请输入十进制金额，并检查数值范围和小数精度。',
  number: '请检查数字的范围和精度。',
  date: '请检查日期和区间端点。',
};

function hint(column: FilterColumn) {
  return `「${column.label ?? column.field}」筛选值无效。${hints[column.kind ?? 'text'] ?? '请修改或清除此列条件。'}`;
}

const decimal = /^[+-]?(?:\d+(?:\.\d*)?|\.\d+)$/;

const formats: Partial<Record<ColumnKind, (value: string) => boolean>> = {
  uuid: (v) => uuidPattern.test(v),
  decimal: (v) => decimal.test(v),
  number: (v) => decimal.test(v) && Number.isFinite(Number(v)),
};

export function inputHint(
  query: Pick<GridQuery, 'filters'>,
  columns: FilterColumn[],
) {
  for (const group of query.filters) {
    const column = lookup(columns, group.field);
    const format = column?.kind && formats[column.kind];
    if (
      format &&
      group.conditions.some(
        ({ value, valueTo }) =>
          !format(value) || (valueTo != null && !format(valueTo)),
      )
    ) {
      return hint(column);
    }
  }
  return undefined;
}

export function serverHint(error: unknown, columns: FilterColumn[]) {
  const response = (
    error as {
      response?: {
        status?: number;
        data?: { error?: { validationErrors?: { members?: unknown[] }[] } };
      };
    } | null
  )?.response;
  const failures = response?.data?.error?.validationErrors;
  if (response?.status !== 400 || !Array.isArray(failures) || !failures.length)
    return;
  for (const failure of failures) {
    if (!Array.isArray(failure?.members)) continue;
    for (const field of failure.members) {
      const column = typeof field === 'string' && lookup(columns, field);
      if (column) return hint(column);
    }
  }
  return '查询条件无效，请检查关键词、各列筛选和排序。';
}
