import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { type OperationLogDto, queryOperationLogs } from '@/abp/operationLogs';
import Page from './index';

let url = new URLSearchParams();
let menuAvailable = true;
vi.mock('@/hooks/useMenuPaths', () => ({
  useMenuPaths: () =>
    new Set(menuAvailable ? ['/administration/audit-logs'] : []),
}));
let auditAccess = false;
vi.mock('@umijs/max', () => ({
  useAccess: () => ({ canManageAuditLogs: auditAccess }),
  Link: ({ to, children }: { to: string; children: string }) => (
    <a href={to}>{children}</a>
  ),
  useSearchParams: () => [url, vi.fn()],
}));
vi.mock('@/abp/operationLogs', () => ({ queryOperationLogs: vi.fn() }));
vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: { children: React.ReactNode }) => (
    <main>{children}</main>
  ),
}));

const entry: OperationLogDto = {
  id: '1',
  type: '订单',
  subType: '手工审核',
  success: true,
  duration: 44,
  executionTime: '2026-02-01T12:00:00Z',
  correlationId: 'trace-123',
};
const query = vi.mocked(queryOperationLogs);
const last = () => query.mock.lastCall?.[0];
const input = () => screen.getByLabelText('跨列搜索操作日志');
const search = (text: string) => {
  fireEvent.change(input(), { target: { value: text } });
  fireEvent.click(screen.getByRole('button', { name: /搜\s*索/ }));
};
const apply = () => fireEvent.click(screen.getByText('应用筛选'));
async function open() {
  fireEvent.click(screen.getByRole('button', { name: /^筛\s*选/ }));
  await screen.findByText('应用筛选');
}
async function result(label: string) {
  await open();
  fireEvent.mouseDown(screen.getByRole('combobox', { name: '业务结果' }));
  fireEvent.click(
    await screen.findByText(label, {
      selector: '.ant-select-item-option-content',
    }),
  );
  apply();
}
async function loaded() {
  render(<Page />);
  await screen.findByText('手工审核');
}
describe('操作日志列表', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    url = new URLSearchParams();
    menuAvailable = true;
    auditAccess = false;
    query.mockResolvedValue({ items: [entry], totalCount: 65 });
  });
  it.each([true, false])(
    '关联审计链接随目标权限显示（授权=%s）',
    async (allowed) => {
      auditAccess = allowed;
      await loaded();
      expect(screen.getByText('trace-123')).toBeInTheDocument();
      expect(!!screen.queryByText('查关联审计日志')).toBe(allowed);
    },
  );
  it('失败原因缺省仍然给出业务结果，列表与详情显示相同的时区', async () => {
    query.mockResolvedValue({
      items: [{ ...entry, success: false }],
      totalCount: 1,
    });
    await loaded();
    const time = screen.getByText(/UTC[+-]\d\d:\d\d/);
    fireEvent.click(screen.getByRole('button', { name: /详\s*情/ }));
    const detail = within(await screen.findByRole('dialog'));
    expect(detail.getByText('业务结果')).toBeInTheDocument();
    expect(detail.getByText('失败')).toBeInTheDocument();
    expect(detail.getByText(/未记录具体原因/)).toBeInTheDocument();
    expect(detail.getByText(time.textContent as string)).toBeInTheDocument();
  });

  it('套餐未开放审计时保留关联 ID，不给出无法进入的链接', async () => {
    auditAccess = true;
    menuAvailable = false;
    await loaded();
    expect(screen.getByText('trace-123')).toBeInTheDocument();
    expect(screen.queryByText('查关联审计日志')).toBeNull();
  });
  it('关联 ID 中的特殊字符不能改变链接参数', async () => {
    auditAccess = true;
    query.mockResolvedValue({
      items: [{ ...entry, correlationId: 'a&b#c?d' }],
      totalCount: 1,
    });
    render(<Page />);
    expect(
      await screen.findByRole('link', { name: '查关联审计日志' }),
    ).toHaveAttribute(
      'href',
      '/administration/audit-logs?correlationId=a%26b%23c%3Fd',
    );
  });
  it('同页切换关联 ID 后只查询新链路，离开联查恢复普通列表', async () => {
    url.set('correlationId', 'trace-first');
    const view = render(<Page />);
    const active = () => last()?.filters;
    await waitFor(() =>
      expect(active()?.[0]?.conditions[0].value).toBe('trace-first'),
    );
    url.set('correlationId', 'trace-next');
    view.rerender(<Page />);
    await waitFor(() =>
      expect(active()?.[0]?.conditions[0].value).toBe('trace-next'),
    );
    url.delete('correlationId');
    view.rerender(<Page />);
    await waitFor(() => expect(active()).toEqual([]));
  });

  it('深链仅设置初始条件，清空后新请求不再带关联 ID', async () => {
    url = new URLSearchParams('correlationId=test-id');
    await loaded();
    expect(last()?.filters).toEqual([
      {
        field: 'correlationId',
        join: 'and',
        conditions: [{ op: 'eq', value: 'test-id' }],
      },
    ]);
    fireEvent.click(screen.getByText('清空筛选'));
    await waitFor(() => expect(last()?.filters).toEqual([]));
  });
  it('分页、失败筛选和耗时排序一同传递，用户选择的排序替代默认顺序', async () => {
    await loaded();
    await result('失败');
    await waitFor(() => expect(last()?.filters[0]?.field).toBe('success'));
    fireEvent.click(screen.getByRole('columnheader', { name: /耗时/ }));
    await waitFor(() =>
      expect(last()?.sort).toEqual([{ field: 'duration', direction: 'asc' }]),
    );
    fireEvent.click(screen.getByRole('columnheader', { name: /耗时/ }));
    await waitFor(() => expect(last()?.sort[0]?.direction).toBe('desc'));
    fireEvent.click(screen.getByText('3'));
    await waitFor(() =>
      expect(last()).toEqual({
        skipCount: 40,
        maxResultCount: 20,
        sort: [{ field: 'duration', direction: 'desc' }],
        filters: [
          {
            field: 'success',
            join: 'and',
            conditions: [{ op: 'eq', value: 'false' }],
          },
        ],
      }),
    );
  });
  it('关键词与列条件一起传递', async () => {
    await loaded();
    search(' invoice ');
    await open();
    fireEvent.change(screen.getByLabelText('模块'), {
      target: { value: '订单' },
    });
    apply();
    await waitFor(() =>
      expect(last()).toMatchObject({
        keyword: 'invoice',
        filters: [
          {
            field: 'type',
            join: 'and',
            conditions: [{ op: 'contains', value: '订单' }],
          },
        ],
      }),
    );
  });
  it('输入法确认和草稿保留原查询，提交及清空关键词回到首页并保留列条件', async () => {
    await loaded();
    await result('失败');
    await waitFor(() => expect(last()?.filters[0]?.field).toBe('success'));
    fireEvent.click(screen.getByText('2'));
    await waitFor(() => expect(last()?.skipCount).toBe(20));
    const searchInput = input();
    fireEvent.compositionStart(searchInput);
    fireEvent.change(searchInput, { target: { value: '  运维  ' } });
    fireEvent.keyDown(searchInput, {
      key: 'Enter',
      keyCode: 13,
      isComposing: true,
    });
    fireEvent.compositionEnd(searchInput);
    fireEvent.keyDown(searchInput, { key: 'Enter', keyCode: 229 });
    fireEvent.keyUp(searchInput, { key: 'Enter' });
    expect(last()?.keyword).toBeUndefined();
    expect(searchInput).toHaveValue('  运维  ');
    fireEvent.keyDown(searchInput, { key: 'Enter', keyCode: 13 });
    expect(searchInput).toHaveValue('运维');
    await waitFor(() =>
      expect(last()).toMatchObject({ keyword: '运维', skipCount: 0 }),
    );
    fireEvent.click(screen.getByText('2'));
    await waitFor(() => expect(last()?.skipCount).toBe(20));
    fireEvent.click(screen.getByRole('button', { name: /清除|clear/i }));
    await waitFor(() =>
      expect(last()).toMatchObject({
        skipCount: 0,
        filters: [{ field: 'success' }],
      }),
    );
    expect(last()).not.toHaveProperty('keyword');
  });
  it('切换关键词后旧结果不能覆盖列表，卸载再挂载能加载', async () => {
    let release = () => {};
    query.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          release = () =>
            resolve({
              items: [{ ...entry, subType: '旧请求' }],
              totalCount: 1,
            });
        }),
    );
    const page = render(<Page />);
    await waitFor(() => expect(query).toHaveBeenCalled());
    search('审批');
    await screen.findByText('手工审核');
    expect(query.mock.calls[0][1].aborted).toBe(true);
    await act(async () => release());
    expect(screen.queryByText('旧请求')).toBeNull();
    expect(last()?.keyword).toBe('审批');
    page.unmount();
    await loaded();
    expect(last()?.keyword).toBeUndefined();
  });
  it('错误状态可手动重试', async () => {
    query.mockRejectedValueOnce(new Error('加载失败'));
    render(<Page />);
    fireEvent.click(await screen.findByRole('button', { name: /重\s*试/ }));
    expect(await screen.findByText('手工审核')).toBeInTheDocument();
    expect(screen.queryByText('加载失败，请重试。')).toBeNull();
  });
  it('更换筛选后取消旧请求并忽略其迟到的响应', async () => {
    let release = () => {};
    query.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          release = () => resolve({ items: [], totalCount: 0 });
        }),
    );
    render(<Page />);
    await waitFor(() => expect(query).toHaveBeenCalled());
    await result('成功');
    await screen.findByText('手工审核');
    expect(query.mock.calls[0][1].aborted).toBe(true);
    await act(async () => release());
    expect(screen.getByText('手工审核')).toBeInTheDocument();
  });
  it('服务端校验失败定位到列，修改条件后可继续加载', async () => {
    await loaded();
    query.mockRejectedValueOnce({
      response: {
        status: 400,
        data: {
          error: {
            details: '不应展示的内部详情',
            validationErrors: [
              { members: ['duration'], message: '内部校验消息' },
            ],
          },
        },
      },
    });
    await open();
    fireEvent.change(screen.getByLabelText('耗时（ms）'), {
      target: { value: '1.5' },
    });
    apply();
    expect(
      await screen.findByText(
        '「耗时（ms）」筛选值无效。请检查数字的范围和精度。',
      ),
    ).toBeInTheDocument();
    expect(screen.queryByText(/内部/)).toBeNull();
    await open();
    fireEvent.change(screen.getByLabelText('耗时（ms）'), {
      target: { value: '1' },
    });
    expect(screen.getByLabelText('耗时（ms）')).toHaveValue('1');
    apply();
    expect(screen.getByRole('button', { name: /^筛\s*选/ })).toHaveAttribute(
      'aria-expanded',
      'false',
    );
    await waitFor(() =>
      expect(last()?.filters[0].conditions[0].value).toBe('1'),
    );
    await screen.findByText('手工审核');
    expect(last()?.filters[0].conditions[0].value).toBe('1');
  });
});
