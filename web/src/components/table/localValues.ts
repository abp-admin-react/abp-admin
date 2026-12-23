import type { GridCondition } from '@/abp/gridQuery';
import { parseApiDate } from '@/utils/time';
import type { ColumnKind } from './validation';
export type KeywordField<T> = string | ((row: T) => unknown);

export function valueAt(row: unknown, path: string): unknown {
  return path
    .split('.')
    .reduce<unknown>(
      (value, key) =>
        value != null && typeof value === 'object'
          ? (value as Record<string, unknown>)[key]
          : undefined,
      row,
    );
}

export function matchesKeyword<T>(
  row: T,
  fields: readonly KeywordField<T>[],
  keyword: string,
): boolean {
  const term = keyword.toLowerCase();
  return fields.some((field) => {
    const value =
      typeof field === 'function' ? field(row) : valueAt(row, field);
    return value != null && String(value).toLowerCase().includes(term);
  });
}

const collator = new Intl.Collator('zh-CN', {
  numeric: true,
  sensitivity: 'base',
});
const decimalPattern = /^([+-]?)(\d*)(?:\.(\d*))?$/;
function decimalParts(value: unknown) {
  const match = decimalPattern.exec(String(value));
  if (!match || !(match[2] || match[3])) return undefined;
  const whole = match[2].replace(/^0+/, '');
  const fraction = (match[3] ?? '').replace(/0+$/, '');
  return {
    whole,
    fraction,
    sign: (whole || fraction) && match[1] === '-' ? -1 : 1,
  };
}

export function compareDecimal(a: unknown, b: unknown): number {
  const left = decimalParts(a);
  const right = decimalParts(b);
  if (!left || !right) return Number(Boolean(left)) - Number(Boolean(right));
  if (left.sign !== right.sign) return left.sign - right.sign;
  const lexical = (x: string, y: string) => (x === y ? 0 : x < y ? -1 : 1);
  const difference =
    left.whole.length - right.whole.length ||
    lexical(left.whole, right.whole) ||
    lexical(left.fraction, right.fraction);
  return difference === 0 ? 0 : left.sign * difference;
}

function timestamp(value: unknown): number {
  const time =
    value == null ? NaN : (parseApiDate(String(value))?.valueOf() ?? NaN);
  return Number.isFinite(time) ? time : Number.NEGATIVE_INFINITY;
}
function compare(kind: ColumnKind, a: unknown, b: unknown): number {
  if (kind === 'decimal') return compareDecimal(a, b);
  if (kind === 'date' || kind === 'number' || kind === 'boolean') {
    const left = kind === 'date' ? timestamp(a) : Number(a ?? NaN);
    const right = kind === 'date' ? timestamp(b) : Number(b ?? NaN);
    if (!Number.isFinite(left) || !Number.isFinite(right))
      return Number(Number.isFinite(left)) - Number(Number.isFinite(right));
    return left - right;
  }
  return collator.compare(String(a ?? ''), String(b ?? ''));
}
export function localSorter(field: string, kind: ColumnKind = 'text') {
  return (a: unknown, b: unknown) =>
    compare(kind, valueAt(a, field), valueAt(b, field));
}
export function matches(
  value: unknown,
  c: GridCondition,
  kind: ColumnKind = 'text',
): boolean {
  if (value == null) return false;
  const text = String(value).toLowerCase(),
    term = c.value.toLowerCase();
  if (kind === 'decimal' && !decimalParts(value)) return false;
  if (kind === 'number' && !Number.isFinite(Number(value))) return false;
  if (kind === 'date' && !Number.isFinite(timestamp(value))) return false;
  const diff = (input: string) =>
    kind === 'date'
      ? Math.floor(timestamp(value) / 86400000) -
        Math.floor(timestamp(input) / 86400000)
      : kind === 'number' || kind === 'decimal'
        ? compare(kind, value, input)
        : Number(text !== input.toLowerCase());
  switch (c.op) {
    case 'contains':
      return text.includes(term);
    case 'notContains':
      return !text.includes(term);
    case 'startsWith':
      return text.startsWith(term);
    case 'endsWith':
      return text.endsWith(term);
    case 'eq':
      return diff(c.value) === 0;
    case 'ne':
      return diff(c.value) !== 0;
    case 'gt':
      return diff(c.value) > 0;
    case 'gte':
      return diff(c.value) >= 0;
    case 'lt':
      return diff(c.value) < 0;
    case 'lte':
      return diff(c.value) <= 0;
    case 'between':
      return c.valueTo != null && diff(c.value) >= 0 && diff(c.valueTo) <= 0;
  }
}
