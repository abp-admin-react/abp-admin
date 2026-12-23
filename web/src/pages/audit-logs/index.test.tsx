import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import type { PropsWithChildren } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as proModules from '@/abp/proModules';

let mockAccess: Record<string, boolean> = { canExportAuditLogs: true };

let mockSearchParams = new URLSearchParams();

vi.mock('@umijs/max', () => ({
  useAccess: () => mockAccess,
  useLocation: () => ({
    pathname: '/administration/audit-logs',
    search: `?${mockSearchParams}`,
  }),
  Link: ({ to, children }: { to: string; children: string }) => (
    <a href={to}>{children}</a>
  ),
  useSearchParams: () => [mockSearchParams, vi.fn()],
}));

vi.mock('@/abp/proModules', async () => {
  const actual =
    await vi.importActual<typeof import('@/abp/proModules')>(
      '@/abp/proModules',
    );
  return {
    ...actual,
    getAuditLog: vi.fn(),
    exportAuditLogs: vi.fn(),
  };
});

vi.mock('@/abp/dataDictionary', () => ({
  getDataDictionaryByCode: async () => ({
    items: [{ code: 'GET', displayText: '读取' }],
  }),
}));

vi.mock('./EntityChangeHistoryDrawer', () => ({
  default: () => <div data-testid="entity-change-history-drawer" />,
}));

const queries = vi.hoisted(() => ({ read: vi.fn() }));
vi.mock('@/abp/gridQuery', () => ({ postGridQuery: queries.read }));
vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: any) => <main>{children}</main>,
}));

function renderPage(content: React.ReactElement) {
  const client = new QueryClient();
  return render(content, {
    wrapper: ({ children }: PropsWithChildren) => (
      <QueryClientProvider client={client}>
        <ConfigProvider theme={{ token: { motion: false } }}>
          <App>{children}</App>
        </ConfigProvider>
      </QueryClientProvider>
    ),
  });
}

describe('审计日志', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockSearchParams = new URLSearchParams();
    mockAccess = { canExportAuditLogs: true };
    queries.read.mockResolvedValue({ items: [], totalCount: 0 });
    vi.mocked(proModules.exportAuditLogs).mockResolvedValue({ isQueued: true });
  });

  it('切换详情后旧响应不会覆盖当前记录，失败只重试当前详情', async () => {
    const { default: Page } = await import('./index');
    queries.read.mockResolvedValue({
      items: [
        { id: 'a', userName: '用户甲' },
        { id: 'b', userName: '用户乙' },
      ],
      totalCount: 2,
    });
    const late = Promise.withResolvers<API.AuditLogDto>();
    vi.mocked(proModules.getAuditLog)
      .mockReturnValueOnce(late.promise)
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce({
        id: 'b',
        actions: [{ serviceName: '当前调用' }],
      });
    renderPage(<Page />);
    const open = async (label: RegExp) => {
      const row = await screen.findByRole('row', { name: label });
      fireEvent.click(within(row).getByRole('button', { name: /详\s*情/ }));
    };
    await open(/用户甲/);
    const dialog = await screen.findByRole('dialog', { name: '审计详情' });
    fireEvent.click(
      within(dialog).getByRole('button', { name: /close|关\s*闭/i }),
    );
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(vi.mocked(proModules.getAuditLog).mock.calls[0][1]?.aborted).toBe(
      true,
    );
    await open(/用户乙/);
    await screen.findByText('审计详情加载失败');
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    await screen.findByText('当前调用');
    await act(async () =>
      late.resolve({ id: 'a', actions: [{ serviceName: '过期调用' }] }),
    );
    expect(screen.queryByText('过期调用')).toBeNull();
    expect(screen.getByText('当前调用')).toBeVisible();
    expect(queries.read).toHaveBeenCalledOnce();
    expect(
      vi.mocked(proModules.getAuditLog).mock.calls.map(([id]) => id),
    ).toEqual(['a', 'b', 'b']);
  });

  it('正常的请求不展示异常处置操作，列表与详情使用相同时区', async () => {
    const { default: Page } = await import('./index');
    const row = {
      id: 'ok',
      httpStatusCode: 200,
      url: '/api/health?x=1',
      executionTime: '2026-12-12T07:12:03Z',
    };
    mockAccess = { canHandleAuditLogErrors: true };
    queries.read.mockResolvedValue({ items: [row], totalCount: 1 });
    vi.mocked(proModules.getAuditLog).mockResolvedValue(row);
    renderPage(<Page />);
    const time = await screen.findByText(/UTC[+-]\d\d:\d\d/);
    fireEvent.click(screen.getByRole('button', { name: /详\s*情/ }));
    const details = within(
      await screen.findByRole('dialog', { name: '审计详情' }),
    );
    expect(
      await details.findByText(time.textContent as string),
    ).toBeInTheDocument();
    expect(details.getByText('/api/health?x=1')).toBeInTheDocument();
    expect(screen.queryByText('标记已处理')).toBeNull();
  });

  it('行处理权限取消后收起操作，重新授权不会恢复未提交的备注', async () => {
    const { default: Page } = await import('./index');
    queries.read.mockResolvedValue({
      items: [{ id: 'a', url: '/example', httpStatusCode: 500 }],
      totalCount: 1,
    });
    mockAccess = { canHandleAuditLogErrors: true };
    vi.mocked(proModules.getAuditLog).mockResolvedValue({
      id: 'a',
      url: '/example',
      httpStatusCode: 500,
    });
    const view = renderPage(<Page />);
    fireEvent.click(await screen.findByRole('button', { name: /详\s*情/ }));
    fireEvent.click(await screen.findByText('标记已处理'));
    fireEvent.change(await screen.findByPlaceholderText('处置备注（可选）'), {
      target: { value: '待办' },
    });
    mockAccess = {};
    view.rerender(<Page />);
    await waitFor(() =>
      expect(screen.queryByPlaceholderText('处置备注（可选）')).toBeNull(),
    );
    expect(screen.queryByText('标记已处理')).toBeNull();
    mockAccess = { canHandleAuditLogErrors: true };
    view.rerender(<Page />);
    expect(screen.queryByPlaceholderText('处置备注（可选）')).toBeNull();
    fireEvent.click(screen.getByText('标记已处理'));
    expect(await screen.findByPlaceholderText('处置备注（可选）')).toHaveValue(
      '',
    );
  });

  it('同页切换关联 ID 后只查询新链路，离开联查恢复普通列表', async () => {
    mockSearchParams.set('correlationId', 'trace-first');
    const { default: Page } = await import('./index');
    const view = renderPage(<Page />);
    const active = () => queries.read.mock.lastCall?.[1]?.filters;
    await waitFor(() =>
      expect(active()?.[0]?.conditions[0].value).toBe('trace-first'),
    );
    mockSearchParams.set('correlationId', 'trace-next');
    view.rerender(<Page />);
    await waitFor(() =>
      expect(active()?.[0]?.conditions[0].value).toBe('trace-next'),
    );
    mockSearchParams.delete('correlationId');
    view.rerender(<Page />);
    await waitFor(() => expect(active()).toEqual([]));
  });

  it('加载全量查询接口并将深链关联 ID 作为可清除的初始列条件', async () => {
    mockSearchParams.set('correlationId', 'trace-123');
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    await waitFor(() =>
      expect(queries.read).toHaveBeenCalledWith(
        '/api/app/audit-log/query',
        expect.objectContaining({
          filters: [
            {
              field: 'correlationId',
              join: 'and',
              conditions: [{ op: 'eq', value: 'trace-123' }],
            },
          ],
        }),
        expect.any(AbortSignal),
      ),
    );
    fireEvent.click(screen.getByRole('button', { name: '清空筛选' }));
    await waitFor(() =>
      expect(queries.read).toHaveBeenLastCalledWith(
        '/api/app/audit-log/query',
        expect.objectContaining({ filters: [] }),
        expect.any(AbortSignal),
      ),
    );
  });

  it('仅授权用户可导出，导出收到与列表相同的列条件', async () => {
    mockSearchParams.set('correlationId', 'trace-123');
    const { default: Page } = await import('./index');
    const view = renderPage(<Page />);
    await waitFor(() =>
      expect(screen.getByRole('button', { name: /导出 Excel/ })).toBeEnabled(),
    );
    fireEvent.click(screen.getByRole('button', { name: /导出 Excel/ }));
    await waitFor(() =>
      expect(proModules.exportAuditLogs).toHaveBeenCalledWith({
        grid: expect.objectContaining({
          filters: [
            {
              field: 'correlationId',
              join: 'and',
              conditions: [{ op: 'eq', value: 'trace-123' }],
            },
          ],
        }),
      }),
    );
    expect(
      await screen.findByText('结果集较大，已转为后台任务，完成后将邮件通知'),
    ).toBeInTheDocument();
    mockAccess = {};
    view.rerender(<Page />);
    expect(screen.queryByRole('button', { name: /导出 Excel/ })).toBeNull();
  });

  it('导出失败时能看到原因并重新操作', async () => {
    vi.mocked(proModules.exportAuditLogs).mockRejectedValueOnce(
      new Error('暂时无法导出'),
    );
    const { default: Page } = await import('./index');
    renderPage(<Page />);
    const download = screen.getByRole('button', { name: /导出 Excel/ });
    await waitFor(() => expect(download).toBeEnabled());
    fireEvent.click(download);
    expect(await screen.findByText('暂时无法导出')).toBeInTheDocument();
    await waitFor(() => expect(download).toBeEnabled());
  });
});
