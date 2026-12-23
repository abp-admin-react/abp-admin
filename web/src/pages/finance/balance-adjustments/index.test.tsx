import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App as AntdApp, ConfigProvider } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import BalanceAdjustmentsPage, { isValidAdjustmentAmount } from './index';

const mocks = vi.hoisted(() => ({
  access: vi.fn(),
  create: vi.fn(),
  approve: vi.fn(),
  reject: vi.fn(),
  list: vi.fn(),
  getUser: vi.fn(),
  location: vi.fn(),
  push: vi.fn(),
}));

vi.mock('@umijs/max', () => ({
  useAccess: mocks.access,
  useLocation: mocks.location,
  useModel: () => ({ initialState: { currentUser: { userid: 'reviewer' } } }),
  history: { push: mocks.push, replace: vi.fn() },
}));
vi.mock('@/abp/identity', () => ({ getUser: mocks.getUser }));
vi.mock('@/abp/businessGrid', async (original) => ({
  ...(await original<typeof import('@/abp/businessGrid')>()),
  businessGridQueries: { balanceAdjustments: mocks.list },
}));
vi.mock('@/abp/balanceAdjustments', () => ({
  createBalanceAdjustment: mocks.create,
  approveBalanceAdjustment: mocks.approve,
  rejectBalanceAdjustment: mocks.reject,
  getBalanceAdjustments: mocks.list,
}));

function page() {
  return (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <AntdApp>
        <BalanceAdjustmentsPage />
      </AntdApp>
    </ConfigProvider>
  );
}

vi.mock('@/requestErrorConfig', () => ({ isNotFound: () => false }));

describe('用户余额调账', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.access.mockReturnValue({
      canCreateBalanceAdjustments: true,
      canApproveBalanceAdjustments: true,
      canRejectBalanceAdjustments: true,
    });
    mocks.list.mockResolvedValue({ items: [], totalCount: 0 });
    mocks.create.mockResolvedValue({});
    mocks.location.mockReturnValue({
      pathname: '/finance/balance-adjustments',
      search: '',
    });
  });

  it.each([
    '0',
    '-0',
    '0.000',
    '1e2',
    'Infinity',
    '01',
    '1.0000000000000000001',
    '10000000000',
    '9999999999.000000000000000001',
  ])('拒绝非正常金额 %s', (value) => {
    expect(isValidAdjustmentAmount(value)).toBe(false);
  });

  it.each([
    '1',
    '-10.23',
    '0.000000000000000001',
    '9999999999',
    '-9999999998.123',
  ])('接受并保留十进制金额 %s', (value) => {
    expect(isValidAdjustmentAmount(value)).toBe(true);
  });

  it('重复失败提交沿用同一个请求号且保留负数精度', async () => {
    mocks.create
      .mockRejectedValueOnce(new Error('network'))
      .mockResolvedValueOnce({});
    render(page());
    fireEvent.click(screen.getByRole('button', { name: '新建调账申请' }));
    fireEvent.change(await screen.findByLabelText('用户 ID'), {
      target: { value: '11111111-1111-4111-8111-111111111111' },
    });
    fireEvent.mouseDown(screen.getByRole('combobox', { name: '币种' }));
    fireEvent.click(await screen.findByText('USDC'));
    fireEvent.change(screen.getByLabelText('调整金额'), {
      target: { value: '-0.000000000000000001' },
    });
    fireEvent.change(screen.getByLabelText('调账原因'), {
      target: { value: '更正余额' },
    });
    fireEvent.click(screen.getByRole('button', { name: '提交申请' }));
    await waitFor(() => expect(mocks.create).toHaveBeenCalledTimes(1));
    await screen.findByRole('button', { name: '重试原申请' });
    fireEvent.click(screen.getByRole('button', { name: '关闭' }));
    await waitFor(() => expect(screen.queryByLabelText('调整金额')).toBeNull());
    fireEvent.click(screen.getByRole('button', { name: '新建调账申请' }));
    const retainedAmount = await screen.findByDisplayValue(
      '-0.000000000000000001',
    );
    expect(retainedAmount).toBeDisabled();
    expect(screen.getByLabelText('用户 ID')).toHaveValue(
      '11111111-1111-4111-8111-111111111111',
    );
    expect(screen.getByLabelText('调账原因')).toHaveValue('更正余额');
    expect(screen.getByText('USDC')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: '重试原申请' }));
    await waitFor(() => expect(mocks.create).toHaveBeenCalledTimes(2));
    expect(mocks.create.mock.calls[1][0]).toEqual(
      mocks.create.mock.calls[0][0],
    );
    expect(mocks.create.mock.calls[1][0]).toMatchObject({
      requestId: expect.any(String),
      amount: '-0.000000000000000001',
      currency: 4,
    });
    await screen.findByText('调账申请已提交，等待审批');
    await waitFor(() => expect(screen.queryByLabelText('调整金额')).toBeNull());
    fireEvent.click(screen.getByRole('button', { name: '新建调账申请' }));
    expect(await screen.findByLabelText('调整金额')).toHaveValue('');
    expect(screen.getByText('USDT')).toBeInTheDocument();
    expect(screen.getByLabelText('用户 ID')).toBeEnabled();
    expect(screen.getByLabelText('调账原因')).toHaveValue('');
  });

  it('服务端明确拒绝后保留原值并允许修正提交', async () => {
    mocks.create.mockRejectedValueOnce({ response: { status: 400 } });
    render(page());
    fireEvent.click(screen.getByRole('button', { name: '新建调账申请' }));
    fireEvent.change(await screen.findByLabelText('用户 ID'), {
      target: { value: '11111111-1111-4111-8111-111111111111' },
    });
    fireEvent.change(screen.getByLabelText('调整金额'), {
      target: { value: '1.01' },
    });
    fireEvent.change(screen.getByLabelText('调账原因'), {
      target: { value: '更正余额' },
    });
    fireEvent.click(screen.getByRole('button', { name: '提交申请' }));
    await waitFor(() => expect(mocks.create).toHaveBeenCalledTimes(1));
    const amount = screen.getByLabelText('调整金额');
    expect(amount).toHaveValue('1.01');
    expect(amount).toBeEnabled();
    fireEvent.change(amount, { target: { value: '1.02' } });
    fireEvent.click(screen.getByRole('button', { name: '提交申请' }));
    await screen.findByText('调账申请已提交，等待审批');
    expect(mocks.create).toHaveBeenLastCalledWith(
      expect.objectContaining({ amount: '1.02', reason: '更正余额' }),
    );
  });

  it('缺少创建权限时隐藏申请入口', () => {
    mocks.access.mockReturnValue({});
    render(page());
    expect(screen.queryByRole('button', { name: '新建调账申请' })).toBeNull();
  });

  it('从余额页发起时锁定目标用户，并显示已核实的账号', async () => {
    const userId = '11111111-1111-4111-8111-111111111111';
    mocks.location.mockReturnValue({
      pathname: '/finance/balance-adjustments',
      search: `?createFor=${userId}`,
    });
    mocks.access.mockReturnValue({
      canCreateBalanceAdjustments: true,
      canManageUsers: true,
    });
    mocks.getUser.mockResolvedValue({
      id: userId,
      userName: 'target-user',
      extraProperties: { Nickname: '同名用户' },
      email: 'target@example.test',
    });
    render(page());
    expect(
      await screen.findByText('调整对象：同名用户 (target@example.test)'),
    ).toBeTruthy();
    const userField = screen.getByLabelText('用户 ID');
    expect(userField).toBeDisabled();
    expect(userField).toHaveValue(userId);
    fireEvent.change(screen.getByLabelText('调整金额'), {
      target: { value: '0.000000000000000001' },
    });
    fireEvent.change(screen.getByLabelText('调账原因'), {
      target: { value: '核对后的调整' },
    });
    fireEvent.click(screen.getByRole('button', { name: '提交申请' }));
    await waitFor(() =>
      expect(mocks.create).toHaveBeenCalledWith(
        expect.objectContaining({
          userId,
          currency: 3,
          amount: '0.000000000000000001',
        }),
      ),
    );
  });

  it.each([true, false])(
    '已通过调账的查看分录权限为 %s',
    async (canViewFinanceVouchers) => {
      mocks.access.mockReturnValue({ canViewFinanceVouchers });
      const ledgerVoucherId = 'v/1 +2&admin=true';
      mocks.list.mockResolvedValue({
        items: [
          {
            id: 'approved',
            amount: '0.01',
            currency: 3,
            userId: 'user',
            status: 1,
            ledgerVoucherId,
            creationTime: '2026-12-01T10:23:00Z',
          },
        ],
        totalCount: 1,
      });
      render(page());
      fireEvent.click(await screen.findByRole('button', { name: /详\s*情/ }));
      if (canViewFinanceVouchers) {
        fireEvent.click(
          await screen.findByRole('button', { name: '查看分录' }),
        );
        expect(mocks.push).toHaveBeenCalledExactlyOnceWith(
          '/finance/transactions?voucherId=v%2F1%20%2B2%26admin%3Dtrue',
        );
      } else {
        expect(await screen.findByText(ledgerVoucherId)).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: '查看分录' })).toBeNull();
        expect(mocks.push).not.toHaveBeenCalled();
      }
    },
  );

  it.each(['通过', '拒绝'])(
    '审批弹窗在%s前显示完整对象、方向、精确金额与后果',
    async (action) => {
      const row = {
        id: 'adjust-id',
        applicantId: 'someone',
        userId: 'target-abc',
        userDisplayName: '同名',
        currency: 4,
        amount: '-0.123456789123456789',
        reason: '冲销补差',
        status: 0,
        creationTime: '2026-12-01T10:23:00Z',
      };
      mocks.list.mockResolvedValue({ items: [row], totalCount: 1 });
      mocks.approve.mockResolvedValue({ ...row, status: 1 });
      mocks.reject.mockResolvedValue({ ...row, status: 2 });
      render(page());
      fireEvent.click(await screen.findByRole('button', { name: /详\s*情/ }));
      const approving = action === '通过';
      fireEvent.click(
        await screen.findByRole('button', {
          name: approving ? /通\s*过/ : /拒\s*绝/,
        }),
      );
      const button = await screen.findByRole('button', {
        name: approving ? '确认通过并记账' : '确认拒绝',
      });
      const panel = within(button.closest('[role=dialog]') as HTMLElement);
      for (const value of [
        '同名',
        'target-abc',
        '扣减可用余额',
        '-0.123456789123456789 USDC',
        '冲销补差',
        'adjust-id',
      ]) {
        await waitFor(() => expect(panel.getByText(value)).toBeVisible());
      }
      expect(mocks.approve).not.toHaveBeenCalled();
      expect(mocks.reject).not.toHaveBeenCalled();
      if (!approving)
        fireEvent.change(panel.getByLabelText('拒绝原因'), {
          target: { value: '  无依据 ' },
        });
      fireEvent.click(button);
      await waitFor(() =>
        expect(approving ? mocks.approve : mocks.reject).toHaveBeenCalledTimes(
          1,
        ),
      );
      if (approving) expect(mocks.approve).toHaveBeenCalledWith(row.id);
      else expect(mocks.reject).toHaveBeenCalledWith(row.id, '无依据');
      expect(approving ? mocks.reject : mocks.approve).not.toHaveBeenCalled();
    },
  );

  it('本人申请只在具有自批权限时显示审批操作，收回权限后入口消失', async () => {
    mocks.list.mockResolvedValue({
      items: [
        {
          id: 'id',
          status: 0,
          applicantId: 'reviewer',
          userId: 'member',
          amount: '1.20',
          currency: 'USD',
          reason: '验证本人申请',
          creationTime: '2026-12-01T10:23:00Z',
        },
      ],
      totalCount: 1,
    });
    const view = render(page());
    await screen.findByText('验证本人申请');
    fireEvent.click(screen.getByRole('button', { name: /详\s*情/ }));
    expect(await screen.findByText(/本人申请需由其他/)).toBeVisible();
    const approve = () => screen.queryByRole('button', { name: /通\s*过/ });
    const reject = () => screen.queryByRole('button', { name: /拒\s*绝/ });
    expect(approve()).toBeNull();
    expect(reject()).toBeNull();
    const permissions = {
      canApproveBalanceAdjustments: true,
      canRejectBalanceAdjustments: true,
    };
    mocks.access.mockReturnValue({
      ...permissions,
      canApproveOwnBalanceAdjustments: true,
    });
    view.rerender(page());
    expect(approve()).toBeVisible();
    expect(reject()).toBeVisible();
    mocks.access.mockReturnValue(permissions);
    view.rerender(page());
    expect(approve()).toBeNull();
    expect(reject()).toBeNull();
    expect(mocks.approve).not.toHaveBeenCalled();
    expect(mocks.reject).not.toHaveBeenCalled();
  });
});
