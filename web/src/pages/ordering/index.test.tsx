import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App as AntdApp, ConfigProvider } from 'antd';
import type { ComponentPropsWithoutRef } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ModuleAvailabilityContext } from '@/hooks/useModuleAvailability';
import OrderingPage from './index';

const mocks = vi.hoisted(() => ({
  request: vi.fn(),
  access: vi.fn(),
  model: vi.fn(),
  search: vi.fn(),
  query: vi.fn(),
  push: vi.fn(),
  replace: vi.fn(),
  order: { id: 'order-1', orderNo: 'ORD-1', status: 'PendingPayment' },
}));

vi.mock('@umijs/max', () => ({
  request: (path: string, options: unknown) =>
    path.split('?')[0].endsWith('/query')
      ? mocks.query(path, options)
      : mocks.request(path, options),
  useAccess: mocks.access,
  useLocation: () => ({
    pathname: '/collection/orders',
    search: mocks.search(),
  }),
  useModel: mocks.model,
  history: { push: mocks.push, replace: mocks.replace },
  Link: ({ to, ...props }: ComponentPropsWithoutRef<'a'> & { to: string }) => (
    <a href={to} {...props} />
  ),
}));
vi.mock('@/requestErrorConfig', () => ({
  isNotFound: (error: { response?: { status?: number } }) =>
    error.response?.status === 404,
}));
function page(acceptsOrders = true) {
  return (
    <ModuleAvailabilityContext.Provider
      value={{
        version: 1,
        initialized: true,
        states: { Orders: acceptsOrders, Collection: acceptsOrders },
      }}
    >
      <ConfigProvider theme={{ token: { motion: false } }}>
        <AntdApp>
          <OrderingPage />
        </AntdApp>
      </ConfigProvider>
    </ModuleAvailabilityContext.Provider>
  );
}
function renderPage(acceptsOrders = true) {
  return render(page(acceptsOrders));
}

describe('订单操作', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.request.mockResolvedValue([]);
    mocks.query.mockResolvedValue({ items: [mocks.order], totalCount: 1 });
    mocks.access.mockReturnValue({ canViewOwnOrders: true });
    mocks.model.mockReturnValue({});
    mocks.search.mockReturnValue('');
  });

  it('订单类型改变时清除旧金额条件，新查询使用对应金额字段', async () => {
    mocks.access.mockReturnValue({ canViewAllOrders: true });
    mocks.query.mockImplementation(async (path: string, { data }) => ({
      items: [
        {
          ...mocks.order,
          orderNo: path.includes('TopUp') ? 'TOP-UP' : `业务-${data.skipCount}`,
        },
      ],
      totalCount: 21,
    }));
    const view = renderPage();
    await screen.findByText('业务-0');
    const amount = async (label: string, field: string) => {
      fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
      fireEvent.change(await screen.findByLabelText(label), {
        target: { value: '4.50' },
      });
      fireEvent.click(screen.getByText('应用筛选'));
      await waitFor(() =>
        expect(mocks.query.mock.lastCall?.[1].data.filters).toEqual([
          { field, join: 'and', conditions: [{ op: 'eq', value: '4.50' }] },
        ]),
      );
    };
    await amount('标价（USD）', 'amount');
    fireEvent.click(screen.getByText('2', { selector: 'a' }));
    await screen.findByText('业务-20');
    mocks.search.mockReturnValue('?view=all&orderType=TopUp');
    view.rerender(page());
    await screen.findByText('TOP-UP');
    expect(mocks.query.mock.lastCall?.[1].data).toMatchObject({
      filters: [],
      skipCount: 0,
    });
    await amount('入账金额', 'payAmount');
  });

  it('创建请求只发一次，提交中无法关闭弹窗', async () => {
    const create = Promise.withResolvers<object>();
    mocks.request.mockImplementation((path: string) =>
      path === '/api/app/order' ? create.promise : Promise.resolve([]),
    );
    renderPage();
    fireEvent.click(screen.getByRole('button', { name: /创建订单/ }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('标题'), {
      target: { value: '测试订单' },
    });
    const submit = within(dialog).getByRole('button', { name: '创建订单' });
    act(() => {
      submit.click();
      submit.click();
    });
    const createCalls = () =>
      mocks.request.mock.calls.filter(([path]) => path === '/api/app/order');
    await waitFor(() => expect(createCalls()).toHaveLength(1));
    const cancel = within(dialog).getByRole('button', { name: /取\s*消/ });
    expect(cancel).toBeDisabled();
    fireEvent.click(cancel);
    expect(screen.getByRole('dialog')).toBe(dialog);

    await act(async () => create.resolve(mocks.order));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(createCalls()).toHaveLength(1);
  });

  it('发起支付只请求一次，收到凭据后切换方式会清掉旧凭据', async () => {
    const payment = Promise.withResolvers<object>();
    const requestPath = '/api/app/order/start-pay/order-1';
    mocks.request.mockImplementation((path: string) =>
      path === requestPath ? payment.promise : Promise.resolve([]),
    );
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: /支\s*付/ }));
    const dialog = await screen.findByRole('dialog');
    const method = within(dialog).getByRole('combobox', { name: '支付方式' });
    const submit = within(dialog).getByRole('button', { name: '发起支付' });
    act(() => {
      submit.click();
      submit.click();
    });
    await waitFor(() => expect(method).toBeDisabled());
    expect(
      within(dialog).getByRole('button', { name: /取\s*消/ }),
    ).toBeDisabled();
    await act(async () =>
      payment.resolve({
        outcome: 'ChannelCreated',
        channelPayload: 'weixin://wxpay/test-order',
      }),
    );
    expect(
      await within(dialog).findByText('weixin://wxpay/test-order'),
    ).toBeTruthy();
    expect(
      within(dialog).queryByRole('button', { name: '发起支付' }),
    ).toBeNull();
    expect(
      within(dialog).getByRole('button', { name: '复制支付凭据' }),
    ).toBeTruthy();
    fireEvent.click(
      within(dialog).getByRole('button', { name: '更换支付方式' }),
    );
    expect(within(dialog).queryByText('weixin://wxpay/test-order')).toBeNull();
    expect(
      within(dialog).getByRole('combobox', { name: '支付方式' }),
    ).toBeEnabled();
    expect(
      mocks.request.mock.calls.filter(([path]) => path === requestPath),
    ).toHaveLength(1);
  });

  it('停止受理后保留我的订单和旧订单取消动作', async () => {
    await act(async () => renderPage(false));
    expect(screen.getByText('当前后台账号')).toBeVisible();
    expect(screen.getByText(/不包含关联会员的资产/)).toBeVisible();
    expect(screen.getByRole('tab', { name: '我的订单' })).toBeTruthy();
    expect(screen.queryByRole('tab', { name: '全部订单' })).toBeNull();
    expect(screen.getByRole('button', { name: /创建订单/ })).toBeDisabled();
    expect(
      await screen.findByRole('button', { name: /支\s*付/ }),
    ).toBeDisabled();
    expect(screen.getByRole('button', { name: /取\s*消/ })).toBeEnabled();
  });

  it.each([
    ['', 'Business'],
    ['?orderType=TopUp', 'TopUp'],
  ])('给我的订单接口传入网址所选类型（%s）', async (search, orderType) => {
    mocks.search.mockReturnValue(search);
    mocks.query.mockResolvedValue({ items: [], totalCount: 0 });
    await act(async () => renderPage());
    await waitFor(() => expect(mocks.query).toHaveBeenCalledOnce());
    expect(mocks.query).toHaveBeenCalledWith(
      `/api/app/order/query?orderType=${orderType}`,
      expect.objectContaining({
        method: 'POST',
        data: expect.objectContaining({ maxResultCount: 20 }),
      }),
    );
    expect(!!screen.queryByRole('button', { name: /创建订单/ })).toBe(
      orderType === 'Business',
    );
  });

  it('精确打开充值订单并用真实流水号链接，保留充值口径', async () => {
    const orderId = '85326c91-6b75-4ef0-9429-3f6e8af7c65f';
    const owner = '74326c91-6b75-4ef0-9429-3f6e8af7c65f';
    const txnId = '50326c91-6b75-4ef0-9429-3f6e8af7c65f';
    mocks.search.mockReturnValue(`?orderId=${orderId}`);
    mocks.access.mockReturnValue({
      canViewAllOrders: true,
      canViewMemberFunds: true,
    });
    mocks.request.mockResolvedValue({
      id: orderId,
      orderNo: 'TOPUP-785',
      userId: owner,
      orderType: 'TopUp',
      status: 'Paid',
      payChannel: 'BalanceUsdt',
      payAmount: '7.13',
      payCurrency: 'USDT',
      paidAt: '2026-11-17T01:00:00Z',
      balanceTxnId: txnId,
    });
    renderPage(false);
    await screen.findByText('充值入账详情 · TOPUP-785');
    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByText('账户充值 · 入账 7.13 USDT')).toBeTruthy();
    expect(within(dialog).getByText('已入账')).toBeTruthy();
    expect(within(dialog).queryByText(/余额支付/)).toBeNull();
    expect(
      within(dialog).getByRole('link', { name: `查看余额流水 ${txnId}` }),
    ).toHaveAttribute(
      'href',
      `/collection/member-funds?userId=${owner}&txnId=${txnId}`,
    );
    expect(mocks.request).toHaveBeenCalledExactlyOnceWith(
      `/api/app/order-admin/${orderId}`,
      { method: 'GET' },
    );
  });

  it('订单查看角色可见收款单号，且不会额外请求受限收款详情', async () => {
    const orderId = '85326c91-6b75-4ef0-9429-3f6e8af7c65f';
    const paymentId = '74326c91-6b75-4ef0-9429-3f6e8af7c65f';
    mocks.search.mockReturnValue(`?orderId=${orderId}`);
    mocks.access.mockReturnValue({ canViewAllOrders: true });
    mocks.request.mockResolvedValue({
      id: orderId,
      orderNo: 'ORD-5',
      orderType: 'Business',
      subject: '测试订单',
      status: 'Paid',
      payChannel: 'AlipayPrecreate',
      collectionId: paymentId,
    });
    renderPage();
    await screen.findByText('订单详情 · ORD-5');
    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByText(`渠道收款单 ${paymentId}`)).toBeTruthy();
    expect(
      within(dialog).queryByRole('link', { name: /查看渠道收款单/ }),
    ).toBeNull();
    expect(mocks.request).toHaveBeenCalledExactlyOnceWith(
      `/api/app/order-admin/${orderId}`,
      { method: 'GET' },
    );
  });

  it('订单不存在时保留列表并可清除深链', async () => {
    const orderId = '85326c91-6b75-4ef0-9429-3f6e8af7c65f';
    mocks.search.mockReturnValue(`?view=all&orderId=${orderId}`);
    mocks.access.mockReturnValue({ canViewAllOrders: true });
    mocks.request.mockRejectedValue({ response: { status: 404 } });
    renderPage();
    expect(await screen.findByText('未找到该订单')).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: '查看订单列表' }));
    expect(mocks.replace).toHaveBeenCalledWith('/collection/orders?view=all');
  });

  it.each(['空结果', '卸载后返回'])(
    '我的余额流水%s时不查询关联订单',
    async (scenario) => {
      mocks.search.mockReturnValue('?view=txns');
      let release!: (result: unknown) => void;
      mocks.query.mockReturnValueOnce(
        new Promise((resolve) => {
          release = resolve;
        }),
      );
      const view = renderPage();
      await waitFor(() => expect(mocks.query).toHaveBeenCalledOnce());
      const [path, { signal }] = mocks.query.mock.calls[0];
      expect(path).toBe('/api/app/collection-balance/my-txns/query');
      const late = scenario === '卸载后返回';
      if (late) view.unmount();
      expect(signal.aborted).toBe(late);
      const items = late ? [{ id: 'old-txn' }] : [];
      await act(async () => release({ items, totalCount: items.length }));
      expect(mocks.request).not.toHaveBeenCalledWith(
        expect.stringContaining('/order-refs-by-balance-txn?'),
        expect.anything(),
      );
    },
  );

  it('我的余额流水与关联订单复用同一个取消信号', async () => {
    mocks.search.mockReturnValue('?view=txns');
    mocks.query.mockResolvedValue({
      items: [
        {
          id: 'txn-1',
          action: 'DebitReverse',
          refTxnId: 'origin-1',
          amount: '10',
          balanceAfter: '20',
          currency: 'USD',
        },
      ],
      totalCount: 1,
    });
    const view = renderPage();
    const refs =
      '/api/app/order/order-refs-by-balance-txn?balanceTxnIds=origin-1';
    await waitFor(() =>
      expect(mocks.request).toHaveBeenCalledWith(
        refs,
        expect.objectContaining({ method: 'GET' }),
      ),
    );
    const signal = mocks.query.mock.calls[0][1].signal;
    expect(
      mocks.request.mock.calls.find(([path]) => path === refs)?.[1].signal,
    ).toBe(signal);
    expect(signal.aborted).toBe(false);
    view.unmount();
    expect(signal.aborted).toBe(true);
  });

  it('充值入账关联通过用户与流水 ID 精确筛选，空结果保持该范围', async () => {
    const userId = '74326c91-6b75-4ef0-9429-3f6e8af7c65f';
    const txnId = '50326c91-6b75-4ef0-9429-3f6e8af7c65f';
    mocks.search.mockReturnValue(
      `?orderType=TopUp&userId=${userId}&balanceTxnId=${txnId}`,
    );
    mocks.access.mockReturnValue({ canViewAllOrders: true });
    mocks.query.mockResolvedValue({ items: [], totalCount: 0 });
    await act(async () => renderPage());
    await waitFor(() => expect(mocks.query).toHaveBeenCalledOnce());
    expect(mocks.query).toHaveBeenCalledExactlyOnceWith(
      `/api/app/order-admin/query?orderType=TopUp&userId=${userId}&balanceTxnId=${txnId}`,
      expect.objectContaining({
        method: 'POST',
        data: expect.objectContaining({ maxResultCount: 20 }),
      }),
    );
    expect(screen.getByText(`余额流水 ${txnId} 的充值入账记录`)).toBeTruthy();
  });

  it('仅有本人订单权限时，拒绝他人的充值入账筛选', async () => {
    const userId = '74326c91-6b75-4ef0-9429-3f6e8af7c65f';
    const txnId = '50326c91-6b75-4ef0-9429-3f6e8af7c65f';
    mocks.search.mockReturnValue(
      `?orderType=TopUp&userId=${userId}&balanceTxnId=${txnId}`,
    );
    mocks.model.mockReturnValue({
      initialState: { currentUser: { userid: txnId } },
    });
    await act(async () => renderPage());
    expect(screen.getByText('充值入账记录链接无效或没有查看权限')).toBeTruthy();
    expect(screen.queryByRole('table')).toBeNull();
    expect(mocks.query).not.toHaveBeenCalled();
    expect(mocks.request).not.toHaveBeenCalledWith(
      '/api/app/order',
      expect.anything(),
    );
  });
});
