import { describe, it, expect } from 'vitest';
import { formatBytes, formatRetryAfter } from './format';

describe('文件大小', () => {
  it.each([
    [undefined, '-'],
    [null, '-'],
    [Number.NaN, '-'],
    [0, '0 B'],
    [1023, '1023 B'],
    [1024, '1.0 KB'],
    [1536, '1.5 KB'],
    [1024 ** 2 + 1024 ** 2 / 4, '1.3 MB'],
    [1024 ** 3, '1.0 GB'],
    [1024 ** 4, '1.0 TB'],
    [1024 ** 5, '1024.0 TB'],
  ] as const)('%s 字节显示为 %s', (value, expected) => {
    expect(formatBytes(value)).toBe(expected);
  });
});

describe('请求限流的重试等待时间', () => {
  it.each([
    [0, '0 秒'],
    [59, '59 秒'],
    [60, '1 分钟'],
    [61, '1 分 1 秒'],
    [3599, '59 分 59 秒'],
    [3600, '1 小时'],
    [3659, '1 小时'],
    [3661, '1 小时 1 分钟'],
    [86399, '23 小时 59 分钟'],
    [86400, '1 天'],
    [89999, '1 天'],
    [90000, '1 天 1 小时'],
  ] as const)('%i 秒显示为 %s', (seconds, display) => {
    expect(formatRetryAfter(seconds)).toBe(display);
  });
});
