vi.mock('@/abp/gridQuery', () => ({
  postGridQuery: (url: string, input: unknown, signal: AbortSignal) =>
    mockGetCacheKeys(url, input, signal),
}));

import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App as AntdApp } from 'antd';
import type React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

let mockAccess = { canManageCache: true };

vi.mock('@umijs/max', () => ({
  useAccess: () => mockAccess,
}));

const mockGetCacheMonitorInfo = vi.fn();
const mockGetCacheKeys = vi.fn();
const mockGetCacheValue = vi.fn();
const mockUpdateCacheValue = vi.fn();
const mockRefreshCacheKey = vi.fn();

vi.mock('@/abp/proModules', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/abp/proModules')>()),
  getCacheMonitorInfo: (...args: unknown[]) => mockGetCacheMonitorInfo(...args),
  getCacheValue: (...args: unknown[]) => mockGetCacheValue(...args),
  deleteCacheKey: vi.fn(),
  updateCacheValue: (...args: unknown[]) => mockUpdateCacheValue(...args),
  refreshCacheKey: (...args: unknown[]) => mockRefreshCacheKey(...args),
}));

vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: { children: React.ReactNode }) => children,
}));

import CacheMonitorPage from './index';

const redisInfo = {
  backend: 'redis' as const,
  keyPrefix: '',
  totalKeys: 723,
  redisVersion: '8.6.7',
  usedMemoryBytes: 3354368,
  maxMemoryBytes: 0,
};

function renderPage() {
  return render(
    <AntdApp>
      <CacheMonitorPage />
    </AntdApp>,
  );
}

describe('CacheMonitorPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockGetCacheValue.mockReset();
    mockAccess = { canManageCache: true };
    mockGetCacheKeys.mockResolvedValue({ items: [], totalCount: 1 });
  });

  it('挂载自动扫第一页：恰好一次、带默认过滤词 c:（keyPrefix 为空时）', async () => {
    mockGetCacheMonitorInfo.mockResolvedValue(redisInfo);

    renderPage();

    await waitFor(() => {
      expect(mockGetCacheKeys).toHaveBeenCalledTimes(1);
    });
    expect(mockGetCacheKeys).toHaveBeenCalledWith(
      '/api/app/cache-monitor/query?prefix=c%3A',
      expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
      expect.any(AbortSignal),
    );
  });

  it('切换扫描前缀取消先前请求，迟到的旧键不会覆盖新列表', async () => {
    mockGetCacheMonitorInfo.mockResolvedValue(redisInfo);
    const page = (key: string) => ({
      items: [{ key, type: 'string', sizeBytes: 12, ttlSeconds: 60 }],
      totalCount: 1,
    });
    let release = () => {};
    mockGetCacheKeys
      .mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            release = () => resolve(page('c:old'));
          }),
      )
      .mockResolvedValueOnce(page('t:new'));
    renderPage();
    await waitFor(() => expect(mockGetCacheKeys).toHaveBeenCalledOnce());
    const signal = mockGetCacheKeys.mock.calls[0][2] as AbortSignal;
    const prefix = screen.getByLabelText('缓存键扫描范围');
    fireEvent.change(prefix, { target: { value: 't:' } });
    fireEvent.keyDown(prefix, { key: 'Enter', keyCode: 13 });
    await screen.findByText('t:new');
    expect(signal.aborted).toBe(true);
    await act(async () => release());
    expect(mockGetCacheKeys).toHaveBeenCalledTimes(2);
    expect(screen.queryByText('c:old')).toBeNull();
    expect(screen.getByText('t:new')).toBeInTheDocument();
  });

  it('配置了隔离前缀时默认过滤词是 keyPrefix（89b0e9 的头号特性：默认只列本应用键）', async () => {
    mockGetCacheMonitorInfo.mockResolvedValue({
      ...redisInfo,
      keyPrefix: 'AbpAdmin:',
    });

    renderPage();

    await waitFor(() => {
      expect(mockGetCacheKeys).toHaveBeenCalledTimes(1);
    });
    expect(mockGetCacheKeys).toHaveBeenCalledWith(
      '/api/app/cache-monitor/query?prefix=AbpAdmin%3A',
      expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
      expect.any(AbortSignal),
    );
  });

  it('后端为 memory 时不自动扫描', async () => {
    mockGetCacheMonitorInfo.mockResolvedValue({
      ...redisInfo,
      backend: 'memory' as const,
    });

    renderPage();
    await waitFor(() => {
      expect(mockGetCacheMonitorInfo).toHaveBeenCalled();
    });
    expect(mockGetCacheKeys).not.toHaveBeenCalled();
  });

  it('连接失败时不自动扫描，重试连接后只扫一次默认范围', async () => {
    mockGetCacheMonitorInfo
      .mockResolvedValueOnce({
        ...redisInfo,
        connectionError: 'It was not possible to connect',
      })
      .mockResolvedValue(redisInfo);

    renderPage();
    await screen.findByText('Redis 连接失败');
    expect(screen.queryByLabelText('缓存键扫描范围')).toBeNull();
    expect(mockGetCacheKeys).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: '重试连接' }));
    await waitFor(() => expect(mockGetCacheKeys).toHaveBeenCalledOnce());
    expect(screen.queryByText('Redis 连接失败')).toBeNull();
  });

  it('概览首次读取失败仍可重试，恢复后采用应用隔离前缀', async () => {
    mockGetCacheMonitorInfo
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValue({
        ...redisInfo,
        keyPrefix: 'AbpAdmin:',
      });
    renderPage();
    await screen.findByText('加载缓存信息失败');
    expect(mockGetCacheKeys).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: '重试连接' }));
    await waitFor(() => expect(mockGetCacheKeys).toHaveBeenCalledOnce());
    expect(mockGetCacheKeys.mock.calls[0][0]).toBe(
      '/api/app/cache-monitor/query?prefix=AbpAdmin%3A',
    );
    expect(screen.queryByText('加载缓存信息失败')).toBeNull();
  });

  it('infoError 渲染为"连接正常"的降级告警，不显示误报的连接失败', async () => {
    mockGetCacheMonitorInfo.mockResolvedValue({
      ...redisInfo,
      infoError:
        'INFO：This operation is not available unless admin mode is enabled: INFO',
    });

    renderPage();

    await waitFor(() => {
      expect(
        screen.getByText('服务器信息不可用（连接正常，键浏览与操作不受影响）'),
      ).toBeInTheDocument();
    });
    expect(screen.queryByText('Redis 连接失败')).not.toBeInTheDocument();
  });

  it('扫描同时读取概览，同一前缀重扫首页，不提供重复的刷新按钮', async () => {
    mockGetCacheMonitorInfo.mockResolvedValue(redisInfo);
    mockGetCacheKeys.mockResolvedValue({
      items: [{ key: 'c:demo', type: 'hash', sizeBytes: 1, ttlSeconds: null }],
      totalCount: 1,
    });

    renderPage();
    await waitFor(() => {
      expect(mockGetCacheKeys).toHaveBeenCalledTimes(1);
    });

    expect(screen.queryByRole('button', { name: /刷\s*新/ })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /扫\s*描/ }));

    await waitFor(() => {
      expect(mockGetCacheMonitorInfo).toHaveBeenCalledTimes(2);
      expect(mockGetCacheKeys).toHaveBeenCalledTimes(2);
    });
    expect(mockGetCacheKeys).toHaveBeenLastCalledWith(
      '/api/app/cache-monitor/query?prefix=c%3A',
      expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
      expect.any(AbortSignal),
    );
    expect(mockRefreshCacheKey).not.toHaveBeenCalled();
  });

  it('默认只读键摘要，快速切换不会把旧响应写到新键的编辑框', async () => {
    const keys = [
      'c:VeryLongSharedCachePrefix:target-one',
      'c:VeryLongSharedCachePrefix:target-two',
    ];
    mockGetCacheMonitorInfo.mockResolvedValue(redisInfo);
    mockGetCacheKeys.mockResolvedValue({
      items: keys.map((key) => ({ key, type: 'string' })),
      totalCount: 2,
    });
    const slow = Promise.withResolvers<{ content: string; type: string }>();
    mockGetCacheValue
      .mockReturnValueOnce(slow.promise)
      .mockResolvedValueOnce({ type: 'string', content: 'new data' });
    renderPage();
    const open = await screen.findAllByText('查看');
    expect(mockGetCacheValue).not.toHaveBeenCalled();
    expect(screen.queryByText('删除')).toBeNull();
    expect(screen.getByTitle(keys[1])).toHaveTextContent(/….*target-two/);
    fireEvent.click(open[0]);
    fireEvent.click(
      await screen.findByRole('button', { name: /关\s*闭|close/i }),
    );
    fireEvent.click(open[1]);
    await screen.findByText('new data', { selector: 'pre' });
    await act(async () =>
      slow.resolve({ content: 'old data', type: 'string' }),
    );
    expect(screen.queryByText('old data', { selector: 'pre' })).toBeNull();
    expect(screen.getByText(keys[1])).toBeInTheDocument();
    fireEvent.click(screen.getByText('写值 / 改期'));
    expect(screen.getByDisplayValue('new data')).toBeInTheDocument();
    expect(mockUpdateCacheValue).not.toHaveBeenCalled();
  });

  it('写值：hash 键预填 data 字段原文，写值请求携带编辑后的值与过期输入', async () => {
    mockGetCacheMonitorInfo.mockResolvedValue(redisInfo);
    mockGetCacheKeys.mockResolvedValue({
      items: [
        {
          key: 'c:Demo.Cache,k:AbpAdmin:x',
          type: 'hash',
          sizeBytes: 1,
          ttlSeconds: 600,
        },
      ],
      totalCount: 1,
    });
    mockGetCacheValue.mockResolvedValue({
      key: 'c:Demo.Cache,k:AbpAdmin:x',
      type: 'hash',
      ttlSeconds: 600,
      content: 'absexp = -1\nsldexp = 12000000000\ndata = {"value":null}',
      truncated: false,
      dataField: '{"value":null}',
    });
    mockUpdateCacheValue.mockResolvedValue({});

    renderPage();
    await waitFor(() => {
      expect(mockGetCacheKeys).toHaveBeenCalledTimes(1);
    });

    fireEvent.click(screen.getByText('查看'));

    fireEvent.click(await screen.findByText('写值 / 改期'));
    const textarea = await screen.findByPlaceholderText(
      '未能预填（非 RedisCache 条目或值超限），请粘贴完整值',
    );
    expect(textarea).toHaveValue('{"value":null}');
    fireEvent.change(textarea, { target: { value: '{"value":"patched"}' } });

    fireEvent.click(screen.getByRole('button', { name: '写 值' }));

    await waitFor(() => {
      expect(mockUpdateCacheValue).toHaveBeenCalledTimes(1);
    });
    expect(mockUpdateCacheValue).toHaveBeenCalledWith({
      key: 'c:Demo.Cache,k:AbpAdmin:x',
      value: '{"value":"patched"}',
      absoluteExpirationSeconds: undefined,
      slidingExpirationSeconds: undefined,
    });
    expect(mockRefreshCacheKey).not.toHaveBeenCalled();
  });
});
