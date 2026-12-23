import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App as AntdApp } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import TransactionsPage from './index';

const mocks = vi.hoisted(() => ({
  list: vi.fn(),
  detail: vi.fn(),
  location: vi.fn(),
  access: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  Link: ({ to, children }: { to: string; children: string }) => (
    <a href={to}>{children}</a>
  ),
  useAccess: mocks.access,
  useLocation: mocks.location,
}));
vi.mock('@/abp/finance', () => ({
  financeGridQueries: { vouchers: mocks.list },
  getVoucher: mocks.detail,
  financeErrorText: () => '加载失败',
  isFinanceForbidden: () => false,
}));
vi.mock('@/requestErrorConfig', () => ({ isNotFound: () => false }));

describe('分录查询页', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.access.mockReturnValue({ canViewFinanceVouchers: true });
    mocks.location.mockReturnValue({ search: '' });
    mocks.list.mockResolvedValue({ items: [], totalCount: 0 });
    mocks.detail.mockReset();
  });

  it('跨页后提交业务范围返回首页，列条件和业务范围一起查询', async () => {
    mocks.list.mockImplementation(
      async ({ skipCount, filters }, _signal, scope) => ({
        items: [
          {
            id: 'v',
            voucherNo: filters.length
              ? '已筛选'
              : scope
                ? '范围内'
                : `凭证-${skipCount}`,
            creationTime: '2026-11-13T00:00:00Z',
          },
        ],
        totalCount: scope ? 1 : 21,
      }),
    );
    render(
      <AntdApp>
        <TransactionsPage />
      </AntdApp>,
    );
    await screen.findByText('凭证-0');
    fireEvent.click(screen.getByText('2', { selector: 'a' }));
    await waitFor(() =>
      expect(mocks.list.mock.calls.map(([q]) => q.skipCount)).toEqual([0, 20]),
    );
    await screen.findByText('凭证-20');
    expect(screen.getByLabelText('凭证 ID')).not.toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: '查询范围' }));
    fireEvent.change(screen.getByLabelText('凭证 ID'), {
      target: { value: 'voucher' },
    });
    fireEvent.change(screen.getByLabelText('用户邮箱'), {
      target: { value: 'user@example.test' },
    });
    const form = screen.getByLabelText('用户邮箱').closest('form');
    if (!form) throw new Error('缺少分录查询表单');
    await act(async () => fireEvent.submit(form));
    await screen.findByText('范围内');
    expect(screen.queryByTitle('2')).toBeNull();
    expect(mocks.list.mock.calls.map(([q]) => q.skipCount)).toEqual([0, 20, 0]);
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    await screen.findByText('应用筛选');
    const equals = (name: string) => {
      const combo = screen.getByRole('combobox', { name: `${name}匹配方式` });
      fireEvent.mouseDown(combo);
      fireEvent.keyDown(combo, { key: 'ArrowDown', keyCode: 40 });
      fireEvent.keyDown(combo, { key: 'Enter', keyCode: 13 });
    };
    const enter = (name: string, value: string) =>
      fireEvent.change(screen.getByLabelText(name), { target: { value } });
    equals('用户 ID');
    enter('用户 ID', 'user');
    equals('业务单号');
    enter('业务单号', 'deposit-id');
    equals('业务阶段');
    enter('业务阶段', 'pay');
    fireEvent.mouseDown(screen.getByRole('combobox', { name: '时间匹配方式' }));
    fireEvent.click(
      await screen.findByText('介于', {
        selector: '.ant-select-item-option-content',
      }),
    );
    enter('时间', '2026-11-01');
    enter('时间上限', '2026-11-02');
    fireEvent.click(screen.getByText('应用筛选'));
    await screen.findByText('已筛选');
    expect(mocks.list).toHaveBeenCalledWith(
      expect.objectContaining({
        skipCount: 0,
        maxResultCount: 20,
        filters: expect.arrayContaining([
          {
            field: 'userId',
            join: 'and',
            conditions: [{ op: 'eq', value: 'user' }],
          },
          {
            field: 'bizRefId',
            join: 'and',
            conditions: [{ op: 'eq', value: 'deposit-id' }],
          },
          {
            field: 'phase',
            join: 'and',
            conditions: [{ op: 'eq', value: 'pay' }],
          },
          {
            field: 'creationTime',
            join: 'and',
            conditions: [
              { op: 'between', value: '2026-11-01', valueTo: '2026-11-02' },
            ],
          },
        ]),
      }),
      expect.any(AbortSignal),
      '?voucherId=voucher&email=user%40example.test',
    );
    expect(screen.queryByRole('button', { name: '新建账簿调账' })).toBeNull();
    expect(
      screen.getByRole('link', { name: '返回会计凭证' }).getAttribute('href'),
    ).toBe('/finance/vouchers');
  });

  it('凭证链接打开账户、余额桶及精确余额明细', async () => {
    mocks.location.mockReturnValue({ search: '?voucherId=linked' });
    mocks.access.mockReturnValue({
      canViewFinanceVouchers: true,
      canViewBalanceAdjustments: true,
    });
    mocks.detail.mockResolvedValue({
      id: 'linked',
      voucherNo: 'V-LINKED',
      bizType: 'wallet-adjust',
      bizRefId: 'adjustment',
      phase: 'post',
      creationTime: '2026-11-13T00:00:00Z',
      entries: [
        {
          seq: 1,
          accountCode: '2201',
          ownerType: 'User',
          ownerId: 'user',
          userDisplayName: '财务小林',
          bucket: '',
          debitText: '0',
          creditText: '0.000000000000000001',
          balanceAfterText: '10.000000000000000001',
        },
        {
          seq: 2,
          accountCode: '1001',
          ownerType: 'Agent',
          ownerId: 'AG-123',
          userDisplayName: '不应显示的代理人名',
          debitText: '0.000000000000000001',
          creditText: '0',
        },
      ],
    });
    render(
      <AntdApp>
        <TransactionsPage />
      </AntdApp>,
    );
    expect(await screen.findByText('10.000000000000000001')).toBeVisible();
    expect(
      screen.getByRole('button', { name: '复制用户 ID（财务小林）' }),
    ).toBeVisible();
    expect(screen.getByText('AG-123')).toBeVisible();
    expect(screen.queryByText('不应显示的代理人名')).toBeNull();
    expect(mocks.detail).toHaveBeenCalledWith('linked');
    expect(screen.getByRole('link', { name: 'linked' })).toHaveAttribute(
      'href',
      '/finance/vouchers?voucherId=linked',
    );
    expect(screen.getByRole('link', { name: 'adjustment' })).toHaveAttribute(
      'href',
      '/finance/balance-adjustments?adjustmentId=adjustment',
    );
    expect(
      screen.getByRole('columnheader', { name: /余额桶/ }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('columnheader', { name: /变动后余额/ }),
    ).toBeInTheDocument();
  });

  it('只展示最后选中的流水，忽略迟到的链接或表格请求', async () => {
    mocks.location.mockReturnValue({ search: '?voucherId=linked' });
    mocks.list.mockResolvedValue({
      items: ['first', 'second'].map((id) => ({
        id,
        voucherNo: `凭证-${id}`,
        creationTime: '2026-11-13T00:00:00Z',
      })),
      totalCount: 2,
    });
    const replies: Record<string, (value: unknown) => void> = {};
    mocks.detail.mockImplementation(
      (id: string) =>
        new Promise((resolve) => {
          replies[id] = resolve;
        }),
    );
    render(
      <AntdApp>
        <TransactionsPage />
      </AntdApp>,
    );
    await waitFor(() => expect(replies.linked).toBeTruthy());
    const [first, second] = await screen.findAllByRole('button', {
      name: '查看分录',
    });
    fireEvent.click(first);
    fireEvent.click(second);
    await waitFor(() => expect(replies.second).toBeTruthy());
    const result = (id: string) => ({
      id,
      bizType: 'wallet-adjust',
      creationTime: '2026-11-13T00:00:00Z',
      entries: [],
    });
    await act(async () => replies.second(result('second')));
    expect(await screen.findByText('second')).toBeTruthy();
    await act(async () => {
      replies.first(result('first'));
      replies.linked(result('linked'));
    });
    expect(screen.getByText('second')).toBeTruthy();
    expect(screen.queryByText('first')).toBeNull();
    expect(screen.queryByText('linked')).toBeNull();
  });
});
