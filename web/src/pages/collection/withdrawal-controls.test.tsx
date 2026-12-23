import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import WithdrawalControls from './withdrawal-controls';
import WithdrawalsPage from './withdrawals';

const mocks = vi.hoisted(() => ({
  useAccess: vi.fn(),
  getWithdrawStatus: vi.fn(),
  approveWithdraw: vi.fn(),
  rejectWithdraw: vi.fn(),
  getWithdrawals: vi.fn(),
  getHotWallet: vi.fn(),
  setWithdrawEnabled: vi.fn(),
  setWithdrawHalt: vi.fn(),
  backfillOpening: vi.fn(),
}));

vi.mock('@umijs/max', () => ({
  useAccess: mocks.useAccess,
  useLocation: () => ({ pathname: '/collection/withdrawals', search: '' }),
  Link: ({ to, children }: { to: string; children: ReactNode }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock('@/abp/withdrawal', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/abp/withdrawal')>()),
  ...mocks,
}));
vi.mock('@/abp/businessGrid', async (original) => {
  const grid = await original<typeof import('@/abp/businessGrid')>();
  return {
    ...grid,
    businessGridQueries: {
      ...grid.businessGridQueries,
      withdrawals: mocks.getWithdrawals,
    },
  };
});
vi.mock('@/abp/finance', () => ({
  financeErrorText: (error: Error) => error.message,
}));

function show(content: ReactNode = <WithdrawalControls />) {
  render(<App>{content}</App>);
}

describe('提现启停与开账', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.useAccess.mockReturnValue({
      canAdminWithdrawals: true,
      canManageCollectionWallets: true,
    });
    mocks.getWithdrawStatus.mockResolvedValue({
      enabled: true,
      halt: false,
      feeRate: '0.03',
      pendingCount: 3,
      processingCount: 5,
      broadcastingCount: 2,
      broadcastFailedCount: 1,
    });
    mocks.getWithdrawals.mockResolvedValue({ items: [], totalCount: 0 });
    mocks.getHotWallet.mockResolvedValue({
      configured: true,
      address: 'test-wallet',
      tokenBalances: { USDT: '100' },
      bnb: '1',
      breakerOpen: false,
    });
    mocks.backfillOpening.mockResolvedValue({
      users: 2,
      posted: 1,
      skipped: 1,
    });
  });

  it.each([
    ['提现功能', '关闭提现功能？', 'setWithdrawEnabled', false],
    ['紧急停机', '紧急停止提现？', 'setWithdrawHalt', true],
  ] as const)(
    '确认后才更新%s并读取服务端结果',
    async (label, prompt, action, value) => {
      show();
      const toggle = await screen.findByRole('switch', { name: label });
      fireEvent.click(toggle);
      expect(await screen.findByText(prompt)).toBeTruthy();
      expect(mocks[action]).not.toHaveBeenCalled();
      fireEvent.click(screen.getByRole('button', { name: /取\s*消/ }));
      expect(mocks[action]).not.toHaveBeenCalled();

      mocks.getWithdrawStatus.mockResolvedValue({
        enabled: label !== '提现功能',
        halt: label === '紧急停机',
      });
      fireEvent.click(toggle);
      fireEvent.click(await screen.findByRole('button', { name: /^确\s*认$/ }));
      await waitFor(() =>
        expect(mocks[action]).toHaveBeenCalledExactlyOnceWith(value),
      );
      await waitFor(() =>
        expect(toggle).toHaveAttribute('aria-checked', String(value)),
      );
      expect(mocks.getWithdrawStatus).toHaveBeenCalledTimes(2);
    },
  );

  it('确认后执行存量余额开账并显示处理结果', async () => {
    show();
    await screen.findByRole('switch', { name: '提现功能' });
    fireEvent.click(screen.getByRole('button', { name: '存量余额开账' }));
    expect(mocks.backfillOpening).not.toHaveBeenCalled();
    fireEvent.click(await screen.findByRole('button', { name: '确认开账' }));
    expect(
      await screen.findByText('开账完成：用户 2，过账 1，跳过 1'),
    ).toBeTruthy();
    expect(mocks.backfillOpening).toHaveBeenCalledTimes(1);
  });

  it('确认启停后锁住其他配置操作，直到读回状态', async () => {
    let finish: (() => void) | undefined;
    mocks.setWithdrawEnabled.mockReturnValue(
      new Promise<void>((resolve) => {
        finish = resolve;
      }),
    );
    show();
    const toggle = await screen.findByRole('switch', { name: '提现功能' });
    fireEvent.click(toggle);
    const confirm = await screen.findByRole('button', { name: /^确\s*认$/ });
    fireEvent.click(confirm);
    fireEvent.click(confirm);
    expect(mocks.setWithdrawEnabled).toHaveBeenCalledExactlyOnceWith(false);
    expect(screen.getByRole('switch', { name: '紧急停机' })).toBeDisabled();
    expect(screen.getByRole('button', { name: '存量余额开账' })).toBeDisabled();

    mocks.getWithdrawStatus.mockResolvedValue({ enabled: false, halt: false });
    await act(async () => finish?.());
    expect(toggle).toBeEnabled();
    expect(toggle).not.toBeChecked();
  });

  it('提现状态读取失败时提供重试入口', async () => {
    mocks.getWithdrawStatus.mockRejectedValueOnce(new Error('offline'));
    show();
    expect(await screen.findByText('加载提现状态失败')).toBeTruthy();
    expect(screen.queryByRole('switch')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    expect(
      await screen.findByRole('switch', { name: '提现功能' }),
    ).toBeChecked();
  });

  it('通用设置专员不能读取或变更提现启停', () => {
    mocks.useAccess.mockReturnValue({ canManageSettings: true });
    show();
    expect(screen.queryByRole('switch')).toBeNull();
    expect(screen.queryByRole('button', { name: '存量余额开账' })).toBeNull();
    expect(mocks.getWithdrawStatus).not.toHaveBeenCalled();
  });

  it('提现运营页仅显示运行状态、余额和单据操作，并可直达规则', async () => {
    show(<WithdrawalsPage />);
    expect(await screen.findByText('提现已开启')).toBeTruthy();
    expect(await screen.findByText('USDT 100')).toBeTruthy();
    expect(screen.getByText('提现单')).toBeTruthy();
    await waitFor(() => expect(mocks.getWithdrawals).toHaveBeenCalledOnce());
    expect(screen.queryByText('加载失败，请重试。')).toBeNull();
    expect(
      screen.getByRole('link', { name: '提现规则与启停' }),
    ).toHaveAttribute('href', '/collection/withdrawals?settings=withdraw');
    expect(screen.queryByRole('switch')).toBeNull();
    expect(screen.queryByRole('button', { name: '存量余额开账' })).toBeNull();
    expect(screen.queryByText('费率 0.03')).toBeNull();
  });

  const makeRow = (id: string, status = 'Pending') => ({
    id,
    status,
    userId: 'user',
    currency: 'USDT',
    toAddress: 'test-only',
    amount: '8',
    fee: '1',
    actualAmount: '7',
  });

  it('热钱包未配置时仍能识别完整的目标并拒绝待审订单', async () => {
    const row = {
      ...makeRow('not-configured'),
      networkName: 'BSC',
      toAddress: '0xb56ff1234567',
      userDisplayName: '同名',
    };
    mocks.getHotWallet.mockResolvedValue({ configured: false });
    mocks.getWithdrawals.mockResolvedValue({ items: [row], totalCount: 1 });
    show(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <WithdrawalsPage />
      </ConfigProvider>,
    );
    fireEvent.click(await screen.findByRole('button', { name: /审\s*核/ }));
    expect(screen.getByRole('button', { name: /通\s*过/ })).toBeDisabled();
    expect(
      screen.getByText('热钱包未配置，无法通过提现。'),
    ).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /拒\s*绝/ }));
    const submit = await screen.findByRole('button', { name: '确认拒绝提现' });
    const dialog = submit.closest('[role=dialog]') as HTMLElement;
    for (const fact of ['BSC', row.toAddress, row.id, '7 USDT', '同名', '用户'])
      expect(dialog).toHaveTextContent(fact);
    fireEvent.change(within(dialog).getByLabelText('拒绝原因'), {
      target: { value: '不符合条件' },
    });
    fireEvent.click(submit);
    await waitFor(() =>
      expect(mocks.rejectWithdraw).toHaveBeenCalledExactlyOnceWith(
        row.id,
        '不符合条件',
      ),
    );
    expect(mocks.approveWithdraw).not.toHaveBeenCalled();
  });

  it('单币种熔断不阻断另一币种，批次能分辨同额不同地址并按原币精确合计', async () => {
    const items = [
      {
        ...makeRow('a'),
        currency: 'Usdt',
        actualAmount: '0.100000000000000001',
        toAddress: '0x1111111111111111111111111111111111111111',
      },
      {
        ...makeRow('b'),
        currency: 'Usdt',
        actualAmount: '0.100000000000000001',
        toAddress: '0x2222222222222222222222222222222222222222',
      },
      { ...makeRow('c'), currency: 'Usdc' },
    ];
    mocks.getHotWallet.mockResolvedValue({
      configured: true,
      breakerOpen: true,
      tokenBalances: { USDT: '12', USDC: '8' },
      usdtFloor: '10',
      bnb: '1',
    });
    mocks.getWithdrawals.mockResolvedValue({ items, totalCount: 3 });
    show(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <WithdrawalsPage />
      </ConfigProvider>,
    );
    for (const item of items)
      fireEvent.click(await screen.findByLabelText(`选择提现单 ${item.id}`));
    expect(
      await screen.findByText('USDC 余额低于最低储备。'),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: '批量通过（3）' }),
    ).toBeDisabled();
    expect(screen.getByRole('button', { name: '批量拒绝（3）' })).toBeEnabled();
    fireEvent.click(screen.getByLabelText('选择提现单 c'));
    fireEvent.click(await screen.findByText('批量通过（2）'));
    const dialog = await screen.findByRole('dialog');
    expect(dialog).toHaveTextContent('合计净出账 0.200000000000000002 USDT');
    for (const item of items.slice(0, 2))
      expect(dialog).toHaveTextContent(item.toAddress);
    expect(mocks.approveWithdraw).not.toHaveBeenCalled();
  });

  it('仅待审提现可选，跨页保留勾选，提交新查询清空勾选', async () => {
    mocks.getWithdrawals.mockImplementation(async ({ skipCount, keyword }) => ({
      items:
        skipCount || keyword
          ? [makeRow('last')]
          : [makeRow('first'), makeRow('done', 'Completed')],
      totalCount: keyword ? 1 : 21,
    }));
    show(<WithdrawalsPage />);
    const first = await screen.findByLabelText('选择提现单 first');
    expect(screen.getByLabelText('选择提现单 done')).toBeDisabled();
    expect(screen.queryByText('清除选择')).toBeNull();
    fireEvent.click(first);
    expect(await screen.findByText('批量通过（1）')).toBeTruthy();
    fireEvent.click(screen.getByText('2', { selector: 'a' }));
    fireEvent.click(await screen.findByLabelText('选择提现单 last'));
    expect(await screen.findByText('批量通过（2）')).toBeTruthy();
    fireEvent.click(screen.getByText('1', { selector: 'a' }));
    expect(await screen.findByLabelText('选择提现单 first')).toBeChecked();
    const input = screen.getByLabelText('搜索提现记录');
    fireEvent.change(input, { target: { value: 'last' } });
    fireEvent.keyDown(input, { key: 'Enter', code: 'Enter', keyCode: 13 });
    expect(await screen.findByLabelText('选择提现单 last')).not.toBeChecked();
    expect(screen.queryByText('清除选择')).toBeNull();
  });

  it('跨页返回后剔除已完成记录，批量操作只提交仍待审的单据', async () => {
    let refreshed = false;
    mocks.getWithdrawals.mockImplementation(async ({ skipCount }) => ({
      items: skipCount
        ? [makeRow('last')]
        : [makeRow('first', refreshed ? 'Completed' : 'Pending')],
      totalCount: 21,
    }));
    mocks.approveWithdraw.mockResolvedValue(undefined);
    show(<WithdrawalsPage />);
    fireEvent.click(await screen.findByLabelText('选择提现单 first'));
    fireEvent.click(screen.getByText('2', { selector: 'a' }));
    fireEvent.click(await screen.findByLabelText('选择提现单 last'));
    await screen.findByText('批量通过（2）');
    refreshed = true;
    fireEvent.click(screen.getByText('1', { selector: 'a' }));
    expect(await screen.findByLabelText('选择提现单 first')).toBeDisabled();
    fireEvent.click(await screen.findByText('批量通过（1）'));
    const confirm = await screen.findByRole('dialog');
    expect(confirm).toHaveTextContent('批量通过 1 笔提现？');
    fireEvent.click(within(confirm).getByRole('button', { name: '批量通过' }));
    await waitFor(() =>
      expect(mocks.approveWithdraw).toHaveBeenCalledExactlyOnceWith('last'),
    );
    await waitFor(() => expect(screen.queryByText('清除选择')).toBeNull());
  });

  it('单笔成功后保留其余勾选，单笔和批量提交互斥且不重复处理已离开的记录', async () => {
    const one = Promise.withResolvers<void>();
    const batch = Promise.withResolvers<void>();
    mocks.getWithdrawals
      .mockResolvedValueOnce({
        items: [makeRow('first'), makeRow('last')],
        totalCount: 2,
      })
      .mockResolvedValueOnce({ items: [makeRow('last')], totalCount: 1 })
      .mockResolvedValueOnce({ items: [], totalCount: 0 });
    mocks.approveWithdraw
      .mockReturnValueOnce(one.promise)
      .mockReturnValueOnce(batch.promise);
    show(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <WithdrawalsPage />
      </ConfigProvider>,
    );
    fireEvent.click(await screen.findByLabelText('选择提现单 first'));
    fireEvent.click(screen.getByLabelText('选择提现单 last'));
    fireEvent.click(screen.getAllByRole('button', { name: /^审\s*核$/ })[0]);
    fireEvent.click(await screen.findByRole('button', { name: /^通\s*过$/ }));
    fireEvent.click(
      await screen.findByRole('button', { name: '确认通过提现' }),
    );
    await waitFor(() =>
      expect(mocks.approveWithdraw).toHaveBeenCalledExactlyOnceWith('first'),
    );
    expect(
      screen.getByRole('button', { name: '批量通过（2）' }),
    ).toBeDisabled();
    expect(
      screen.getByRole('button', { name: '批量拒绝（2）' }),
    ).toBeDisabled();
    await act(async () => one.resolve());
    await waitFor(() =>
      expect(screen.queryByLabelText('选择提现单 first')).toBeNull(),
    );
    expect(screen.getByLabelText('选择提现单 last')).toBeChecked();
    fireEvent.click(await screen.findByText('批量通过（1）'));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: '批量通过' }));
    await waitFor(() => expect(mocks.approveWithdraw).toHaveBeenCalledTimes(2));
    expect(screen.getByRole('button', { name: /^审\s*核$/ })).toBeDisabled();
    expect(screen.getByLabelText('选择提现单 last')).toBeDisabled();
    await act(async () => batch.resolve());
    await waitFor(() => expect(screen.queryByText('清除选择')).toBeNull());
    expect(mocks.approveWithdraw.mock.calls).toEqual([['first'], ['last']]);
  });

  it.each([true, false])(
    '排序期间打开批量确认，勾选失效后关闭且不会审批（空结果 %s）',
    async (empty) => {
      const pending = Promise.withResolvers<{
        items: ReturnType<typeof makeRow>[];
        totalCount: number;
      }>();
      mocks.getWithdrawals
        .mockResolvedValueOnce({ items: [makeRow('first')], totalCount: 1 })
        .mockReturnValueOnce(pending.promise);
      show(
        <ConfigProvider theme={{ token: { motion: false } }}>
          <WithdrawalsPage />
        </ConfigProvider>,
      );
      fireEvent.click(await screen.findByLabelText('选择提现单 first'));
      await screen.findByText('批量通过（1）');
      fireEvent.click(screen.getByRole('columnheader', { name: /总额/ }));
      await waitFor(() =>
        expect(mocks.getWithdrawals).toHaveBeenCalledTimes(2),
      );
      fireEvent.click(screen.getByText('批量通过（1）'));
      expect(await screen.findByRole('dialog')).toHaveTextContent(
        '批量通过 1 笔提现',
      );
      await act(async () =>
        pending.resolve(
          empty
            ? { items: [], totalCount: 0 }
            : {
                items: [makeRow('first', 'Completed')],
                totalCount: 1,
              },
        ),
      );
      await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
      if (empty) expect(screen.queryByLabelText('选择提现单 first')).toBeNull();
      else expect(screen.getByLabelText('选择提现单 first')).toBeDisabled();
      expect(screen.queryByText('清除选择')).toBeNull();
      expect(mocks.approveWithdraw).not.toHaveBeenCalled();
    },
  );

  it('跨页读取失败时撤销旧勾选和批量入口，重试不提交任何审批', async () => {
    mocks.getWithdrawals
      .mockResolvedValueOnce({ items: [makeRow('first')], totalCount: 21 })
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce({ items: [makeRow('last')], totalCount: 21 });
    show(<WithdrawalsPage />);
    fireEvent.click(await screen.findByLabelText('选择提现单 first'));
    await screen.findByText('批量通过（1）');
    fireEvent.click(screen.getByText('2', { selector: 'a' }));
    await screen.findByText('加载失败，请重试。');
    await waitFor(() => expect(screen.queryByText('清除选择')).toBeNull());
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    expect(await screen.findByLabelText('选择提现单 last')).not.toBeChecked();
    expect(screen.queryByText('批量通过（1）')).toBeNull();
    expect(mocks.approveWithdraw).not.toHaveBeenCalled();
  });

  it('列表失败时只重试列表，保留成功加载的钱包余额', async () => {
    mocks.getWithdrawals.mockRejectedValueOnce(new Error('offline'));
    show(<WithdrawalsPage />);
    expect(await screen.findByText('加载失败，请重试。')).toBeTruthy();
    expect(await screen.findByText('USDT 100')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    await waitFor(() => expect(mocks.getWithdrawals).toHaveBeenCalledTimes(2));
    expect(screen.queryByText('加载失败，请重试。')).toBeNull();
    expect(mocks.getHotWallet).toHaveBeenCalledOnce();
  });
  it('状态和余额同时失败只重试一次，保留勾选且不触发审批和列表请求', async () => {
    mocks.getWithdrawals.mockResolvedValue({
      items: [makeRow('chosen')],
      totalCount: 1,
    });
    show(<WithdrawalsPage />);
    fireEvent.click(await screen.findByLabelText('选择提现单 chosen'));
    await screen.findByText('批量通过（1）');
    mocks.getWithdrawStatus.mockRejectedValueOnce(new Error('offline'));
    mocks.getHotWallet.mockRejectedValueOnce(new Error('offline'));
    fireEvent.click(
      screen.getByRole('button', { name: /刷新提现状态与余额$/ }),
    );
    await screen.findByText('加载提现状态失败');
    await screen.findByText('加载提现钱包余额失败');
    expect(screen.queryByRole('button', { name: /刷新/ })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    await screen.findByText('USDT 100');
    expect(screen.getByText('提现已开启')).toBeVisible();
    expect(screen.getByLabelText('选择提现单 chosen')).toBeChecked();
    expect(mocks.getHotWallet).toHaveBeenCalledTimes(3);
    expect(mocks.getWithdrawStatus).toHaveBeenCalledTimes(3);
    expect(mocks.getWithdrawals).toHaveBeenCalledOnce();
    expect(mocks.approveWithdraw).not.toHaveBeenCalled();
  });

  it('提现钱包查询失败可重试，并保留提现单可查', async () => {
    mocks.getHotWallet.mockRejectedValueOnce(new Error('offline'));
    mocks.getWithdrawals.mockResolvedValue({
      items: [makeRow('available')],
      totalCount: 1,
    });
    show(<WithdrawalsPage />);
    expect(await screen.findByText('加载提现钱包余额失败')).toBeTruthy();
    expect(
      await screen.findByLabelText('选择提现单 available'),
    ).toBeInTheDocument();
    expect(mocks.getWithdrawals).toHaveBeenCalledOnce();
    expect(screen.queryByText('加载失败，请重试。')).toBeNull();
    expect(screen.queryByText(/热钱包未配置/)).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    expect(await screen.findByText('USDT 100')).toBeTruthy();
    expect(screen.getByLabelText('选择提现单 available')).toBeInTheDocument();
    expect(mocks.getWithdrawals).toHaveBeenCalledOnce();
  });
});
