import { describe, expect, it } from 'vitest';
import {
  compareDecimal,
  localSorter,
  matches,
  matchesKeyword,
} from './localValues';

describe('完整明细的列查询', () => {
  it('金额按数据库原精度排序和区间筛选', () => {
    const low = '9007199254740993.000000000000000001';
    const high = '9007199254740993.000000000000000002';
    expect(compareDecimal(low, high)).toBeLessThan(0);
    expect(compareDecimal('-1.10', '-1.100')).toBe(0);
    expect(compareDecimal('-12', '-2')).toBeLessThan(0);
    const between = (bounds: string[], value: unknown) =>
      matches(
        value,
        { op: 'between', value: bounds[0], valueTo: bounds[1] },
        'decimal',
      );
    expect(between([low, high], high)).toBe(true);
    expect(between([high, high], low)).toBe(false);
    expect(between([low, high], null)).toBe(false);
  });

  it('完整关键词在许可字段内匹配，可以选取嵌套字段', () => {
    const row = {
      name: 'ALPHA beta',
      label: { key: 'code-100' },
      private: 'other',
    };
    expect(matchesKeyword(row, ['name', 'label.key'], 'ha BE')).toBe(true);
    expect(matchesKeyword(row, ['label.key'], '100')).toBe(true);
    expect(matchesKeyword(row, ['name', 'label.key'], 'beta code')).toBe(false);
    expect(matchesKeyword(row, ['name', 'label.key'], 'other')).toBe(false);
  });

  it('日期列按 UTC 日历日比较，排序保留时间', () => {
    const day = { op: 'eq' as const, value: '2025-01-01' };
    const sample = '2025-01-02T03:00:00+08:00';
    expect(matches(sample, day, 'date')).toBe(true);
    expect(matches('2025-01-01T00:09:00', day, 'date')).toBe(true);
    expect(matches(null, day, 'date')).toBe(false);
    expect(
      localSorter('at', 'date')({ at: sample }, { at: '2025-01-01T22:00:00Z' }),
    ).toBeLessThan(0);
  });
});

it('可空数字和日期的升序稳定，未填写的值不会被当成零或引入 NaN', () => {
  const byDuration = localSorter('duration', 'number');
  const rows = [
    { duration: 2 },
    {},
    { duration: 1 },
    { duration: null },
    { duration: 0 },
  ];
  expect(rows.sort(byDuration)).toEqual([
    {},
    { duration: null },
    { duration: 0 },
    { duration: 1 },
    { duration: 2 },
  ]);
  expect(byDuration({ duration: NaN }, {})).toBe(0);
  expect(localSorter('date', 'date')({}, { date: 'invalid' })).toBe(0);
  expect(matches('invalid', { op: 'lt', value: '1' }, 'number')).toBe(false);
});
