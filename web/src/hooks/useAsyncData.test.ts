import { act, renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { useAsyncData } from './useAsyncData';

describe('异步刷新', () => {
  it('内联加载函数变更不会自动重查，手动刷新读取最新参数', async () => {
    const load = vi.fn(async (id: number) => id);
    const { result, rerender } = renderHook(
      (id) => useAsyncData(() => load(id)),
      { initialProps: 1 },
    );
    await waitFor(() => expect(result.current.data).toBe(1));
    rerender(2);
    expect(load).toHaveBeenCalledExactlyOnceWith(1);
    await act(() => result.current.refresh());
    expect(result.current.data).toBe(2);
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('旧响应先返回时不结束最新请求的加载状态', async () => {
    const first = Promise.withResolvers<number>();
    const next = Promise.withResolvers<number>();
    const load = vi
      .fn()
      .mockReturnValueOnce(first.promise)
      .mockReturnValueOnce(next.promise);
    const { result } = renderHook(() => useAsyncData(load));
    act(() => {
      void result.current.refresh();
    });
    await act(async () => first.resolve(1));
    expect(result.current.loading).toBe(true);
    expect(result.current.data).toBeUndefined();
    await act(async () => next.resolve(0));
    expect(result.current).toMatchObject({ data: 0, loading: false });
  });

  it('最新结果已显示时忽略迟到的首次响应', async () => {
    const first = Promise.withResolvers<string>();
    const load = vi
      .fn()
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce('new');
    const { result } = renderHook(() => useAsyncData(load));
    await act(() => result.current.refresh());
    await act(async () => first.resolve('old'));
    expect(result.current).toMatchObject({ data: 'new', loading: false });
  });

  it('首屏失败后允许重试', async () => {
    const load = vi
      .fn()
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce('ok');
    const { result } = renderHook(() => useAsyncData(load));
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.data).toBeUndefined();
    await act(() => result.current.refresh());
    expect(result.current.data).toBe('ok');
  });

  it('手动刷新失败保留已显示的数据并向调用方传递异常', async () => {
    const error = new Error('offline');
    const load = vi
      .fn()
      .mockResolvedValueOnce('ok')
      .mockRejectedValueOnce(error);
    const { result } = renderHook(() => useAsyncData(load));
    await waitFor(() => expect(result.current.data).toBe('ok'));
    await act(async () => {
      await expect(result.current.refresh()).rejects.toBe(error);
    });
    expect(result.current).toMatchObject({ data: 'ok', loading: false });
  });
});
