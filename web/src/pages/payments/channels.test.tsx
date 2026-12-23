import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ModuleAvailabilityContext } from '@/hooks/useModuleAvailability';
import PaymentsPage from './index';

const mocks = vi.hoisted(() => ({
  getPayments: vi.fn(),
  getPayment: vi.fn(),
  getRefunds: vi.fn(),
  refund: vi.fn(),
  access: vi.fn(),
  useLocation: vi.fn(),
  push: vi.fn(),
  replace: vi.fn(),
  deposits: vi.fn(),
}));

vi.mock('@umijs/max', () => ({
  useAccess: mocks.access,
  useLocation: mocks.useLocation,
  useModel: () => ({
    initialState: { currentUser: { userid: 'current-user' } },
  }),
  history: { push: mocks.push, replace: mocks.replace },
  Link: ({ to, children }: { to: string; children: ReactNode }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock('@ant-design/pro-components', async (actual) => ({
  ...(await actual<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({
    children,
    extra,
  }: {
    children: ReactNode;
    extra?: ReactNode;
  }) => (
    <>
      {extra}
      {children}
    </>
  ),
}));
vi.mock('@/abp/businessGrid', async (original) => ({
  ...(await original<typeof import('@/abp/businessGrid')>()),
  businessGridQueries: { payments: mocks.getPayments },
}));
vi.mock('@/abp/collectionAdmin', () => ({
  getCollectionPayments: mocks.getPayments,
  getCollectionPayment: mocks.getPayment,
  getCollectionRefunds: mocks.getRefunds,
  requestCollectionRefund: mocks.refund,
}));
vi.mock('@/requestErrorConfig', () => ({ isNotFound: () => false }));
vi.mock('../settings/channel', () => ({
  PaymentChannelSettings: () => <p>渠道配置面板</p>,
}));
vi.mock('../collection/deposits', () => ({
  default: (props: unknown) => {
    mocks.deposits(props);
    return <p>充值记录面板</p>;
  },
}));
vi.mock('../collection/network', () => ({
  default: () => <p>网络充值配置面板</p>,
}));
vi.mock('../collection/rules', () => ({
  Web3RuleSection: () => <p>充值确认配置面板</p>,
}));

describe('渠道收款记录', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.access.mockReturnValue({ canViewCollectionPayments: true });
    mocks.getPayments.mockResolvedValue({ items: [], totalCount: 0 });
    mocks.getPayment.mockResolvedValue({
      id: 'payment-1',
      status: 'Completed',
      currency: 'Cny',
      amount: '20.50',
    });
    mocks.getRefunds.mockResolvedValue([]);
    mocks.useLocation.mockReturnValue({
      pathname: '/operations/payments',
      search: '',
    });
  });

  it.each([
    ['alipay', 'AlipayPrecreate'],
    ['wechat', 'WechatNative'],
    ['stripe', 'StripeCheckout'],
  ] as const)('%s 历史链接预选渠道并保留渠道列', async (view, channel) => {
    mocks.useLocation.mockReturnValue({
      pathname: '/operations/payments',
      search: `?view=${view}`,
    });
    render(<PaymentsPage />);
    await waitFor(() =>
      expect(mocks.getPayments).toHaveBeenCalledWith(
        expect.objectContaining({
          skipCount: 0,
          maxResultCount: 20,
          filters: [],
        }),
        expect.any(AbortSignal),
        `?channel=${channel}`,
      ),
    );
    expect(
      screen.getByRole('columnheader', { name: /渠道$/ }),
    ).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: '第三方收款' })).toHaveAttribute(
      'aria-selected',
      'true',
    );
  });

  it('渠道只有一个入口，从第二页切换时回到首页并保留状态条件', async () => {
    mocks.useLocation.mockReturnValue({
      pathname: '/operations/payments',
      search: '?view=all',
    });
    mocks.getPayments.mockImplementation(
      async ({ skipCount, filters }, _signal, scope) => ({
        items: [
          {
            id: 'pay-1',
            collectionNo: scope
              ? '筛选后'
              : `第${skipCount}条-${filters.length}`,
            amount: '20.50',
            currency: 'Cny',
            status: 'Completed',
            channel: 'AlipayPrecreate',
            creationTime: '2026-01-01T00:30:00+08:00',
          },
        ],
        totalCount: scope ? 1 : 21,
      }),
    );
    const view = render(<PaymentsPage />);
    await screen.findByText('第0条-0');
    expect(mocks.getPayments).toHaveBeenCalledWith(
      expect.objectContaining({ filters: [] }),
      expect.any(AbortSignal),
      '',
    );
    expect(screen.getByText('全部外部渠道')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    await screen.findByText('应用筛选');
    expect(screen.getAllByRole('combobox', { name: '渠道' })).toHaveLength(1);
    fireEvent.mouseDown(screen.getByRole('combobox', { name: '状态' }));
    fireEvent.click(
      await screen.findByText('已完成', {
        selector: '.ant-select-item-option-content',
      }),
    );
    fireEvent.click(screen.getByText('应用筛选'));
    await screen.findByText('第0条-1');
    fireEvent.click(screen.getByText('2', { selector: 'a' }));
    await screen.findByText('第20条-1');
    fireEvent.mouseDown(screen.getByRole('combobox', { name: '渠道' }));
    fireEvent.click(
      await screen.findByText('支付宝', {
        selector: '.ant-select-item-option-content',
      }),
    );
    const target = mocks.push.mock.lastCall?.[0];
    expect(target.search).toContain('channel=AlipayPrecreate');
    mocks.useLocation.mockReturnValue(target);
    view.rerender(<PaymentsPage />);
    await screen.findByText('筛选后');
    expect(mocks.getPayments).toHaveBeenCalledTimes(4);
    expect(mocks.getPayments).toHaveBeenLastCalledWith(
      expect.objectContaining({
        skipCount: 0,
        maxResultCount: 20,
        filters: [
          {
            field: 'status',
            join: 'and',
            conditions: [{ op: 'eq', value: 'Completed' }],
          },
        ],
      }),
      expect.any(AbortSignal),
      '?channel=AlipayPrecreate',
    );
  });

  it('收款创建时间显示和查询使用同一 UTC 日期', async () => {
    mocks.getPayments.mockResolvedValue({
      items: [
        {
          id: 'pay-1',
          amount: '20.50',
          currency: 'Cny',
          status: 'Completed',
          creationTime: '2026-01-01T00:30:00+08:00',
        },
      ],
      totalCount: 1,
    });
    render(<PaymentsPage />);
    await screen.findByText('2025-12-31 16:30:00');
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    fireEvent.change(await screen.findByLabelText('创建时间（UTC）'), {
      target: { value: '2025-12-31' },
    });
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() =>
      expect(mocks.getPayments).toHaveBeenLastCalledWith(
        expect.objectContaining({
          filters: [
            {
              field: 'creationTime',
              join: 'and',
              conditions: [{ op: 'eq', value: '2025-12-31' }],
            },
          ],
        }),
        expect.any(AbortSignal),
        '',
      ),
    );
  });

  it('充值记录角色直接打开充值，不请求外部渠道接口', () => {
    mocks.access.mockReturnValue({ canViewDepositRecords: true });
    mocks.useLocation.mockReturnValue({
      pathname: '/operations/payments',
      search: '?view=deposits&depositId=deposit-id&status=Confirmed',
    });
    render(<PaymentsPage />);
    expect(screen.getByRole('tab', { name: '账户充值' })).toHaveAttribute(
      'aria-selected',
      'true',
    );
    expect(screen.queryByRole('tab', { name: '第三方收款' })).toBeNull();
    expect(mocks.deposits).toHaveBeenCalledWith(
      expect.objectContaining({
        depositId: 'deposit-id',
        initialStatus: 'Confirmed',
      }),
    );
    expect(screen.queryByLabelText('收款订单')).toBeNull();
    expect(mocks.getPayments).not.toHaveBeenCalled();
    expect(mocks.getPayment).not.toHaveBeenCalled();
  });

  it('链网管理员通过收款配置管理充值，没有第三方渠道时不请求第三方配置', () => {
    mocks.access.mockReturnValue({
      canViewDepositRecords: true,
      canConfigureCollectionNetwork: true,
      canAdminNetwork: true,
    });
    mocks.useLocation.mockReturnValue({
      pathname: '/operations/payments',
      search: '?view=deposits&settings=deposit',
    });
    render(<PaymentsPage />);
    expect(screen.getByText('网络充值配置面板')).toBeTruthy();
    expect(screen.queryByText('渠道配置面板')).toBeNull();
    expect(mocks.deposits).not.toHaveBeenCalled();
  });

  it.each([
    ['Order', 'current-user', true],
    ['Order', 'another-user', false],
    ['Other', 'current-user', false],
  ] as const)(
    '收款明细订单关联按业务类型和所有者授权 (%s %s)',
    async (businessType, userId, linked) => {
      mocks.access.mockReturnValue({
        canViewCollectionPayments: true,
        canViewOwnOrders: true,
      });
      mocks.useLocation.mockReturnValue({
        pathname: '/operations/payments',
        search: '?paymentId=payment-1',
      });
      mocks.getPayment.mockResolvedValue({
        id: 'payment-1',
        status: 'Completed',
        currency: 'Cny',
        amount: '20.50',
        businessType,
        userId,
        businessId: 'order-id',
      });
      render(<PaymentsPage />);
      await screen.findByText('order-id');
      const order = screen.queryByRole('link', { name: '查看订单' });
      if (linked)
        expect(order).toHaveAttribute(
          'href',
          '/collection/orders?orderId=order-id',
        );
      else expect(order).toBeNull();
    },
  );

  it('只配置渠道时不请求交易或退款记录', () => {
    mocks.access.mockReturnValue({ canManagePaymentSettings: true });
    mocks.useLocation.mockReturnValue({
      pathname: '/operations/payments',
      search: '?paymentId=payment-1',
    });
    render(<PaymentsPage />);
    expect(screen.getByText('渠道配置面板')).toBeTruthy();
    expect(screen.queryByLabelText('收款订单')).toBeNull();
    expect(mocks.getPayments).not.toHaveBeenCalled();
    expect(mocks.getPayment).not.toHaveBeenCalled();
    expect(mocks.getRefunds).not.toHaveBeenCalled();
  });

  it('停用后仍可查原退款，进入渠道配置再返回会保留未确认的退款请求号', async () => {
    mocks.access.mockReturnValue({
      canViewCollectionPayments: true,
      canRefundCollectionPayments: true,
      canManagePaymentSettings: true,
    });
    mocks.refund
      .mockRejectedValueOnce(new Error('response lost'))
      .mockResolvedValue({
        id: 'refund-1',
        status: 'Pending',
        currency: 1,
        amount: '2.50',
      });
    const location = {
      pathname: '/operations/payments',
      search: '?paymentId=payment-1',
    };
    mocks.useLocation.mockReturnValue(location);
    const workspace = () => (
      <ModuleAvailabilityContext.Provider
        value={{ version: 1, initialized: true, states: { Collection: false } }}
      >
        <PaymentsPage />
      </ModuleAvailabilityContext.Provider>
    );
    const view = render(workspace());
    expect(screen.getByText('收款已停止受理')).toBeTruthy();
    fireEvent.change(
      await screen.findByRole('textbox', { name: /原路退款金额/ }),
      { target: { value: '2.50' } },
    );
    fireEvent.click(screen.getByRole('button', { name: '发起退款' }));
    const confirmation = await screen.findByRole('tooltip');
    fireEvent.click(within(confirmation).getByRole('button', { name: 'OK' }));
    await waitFor(() => expect(mocks.refund).toHaveBeenCalledOnce());
    const firstInput = mocks.refund.mock.calls[0][0];
    expect(
      await screen.findByText('未收到退款请求结果，请重试原请求'),
    ).toBeTruthy();

    mocks.useLocation.mockReturnValue({
      ...location,
      search: `${location.search}&settings=channels`,
    });
    view.rerender(workspace());
    expect(screen.getByText('渠道配置面板')).toBeTruthy();
    mocks.useLocation.mockReturnValue(location);
    view.rerender(workspace());

    fireEvent.click(
      await screen.findByRole('button', { name: '重试原退款请求' }),
    );
    await waitFor(() => expect(mocks.refund).toHaveBeenCalledTimes(2));
    expect(mocks.refund).toHaveBeenLastCalledWith(firstInput);
  });
});
