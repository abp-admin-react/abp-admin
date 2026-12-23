import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ModuleAvailabilityContext } from '@/hooks/useModuleAvailability';
import VouchersPage from './index';

const mocks = vi.hoisted(() => ({
  access: vi.fn(),
  location: vi.fn(),
  getAdjusts: vi.fn(),
  getVoucher: vi.fn(),
  getVouchers: vi.fn(),
  approveAdjust: vi.fn(),
  updateAdjust: vi.fn(),
}));

vi.mock('@umijs/max', () => ({
  useAccess: mocks.access,
  useLocation: mocks.location,
  useModel: () => ({
    initialState: { currentUser: { userid: 'operator', name: '审批员' } },
  }),
  Link: ({ to, children }: { to: string; children: ReactNode }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock('@/abp/finance', async (original) => ({
  ...(await original<typeof import('@/abp/finance')>()),
  getVoucher: mocks.getVoucher,
  financeGridQueries: {
    vouchers: mocks.getVouchers,
    adjustments: mocks.getAdjusts,
  },
  getAdjustmentClient: () => ({ approve: mocks.approveAdjust }),
  updateAdjust: mocks.updateAdjust,
}));
vi.mock('@/requestErrorConfig', () => ({ isNotFound: () => false }));

const withdrawalId = '21a49a4f-d42e-4fc1-8665-75f0cce722a9';
const withdrawalPath = `/collection/withdrawals?status=all&withdrawalId=${withdrawalId}`;

function vouchers() {
  return (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        <VouchersPage />
      </App>
    </ConfigProvider>
  );
}

describe('会计凭证的提现单链接', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.access.mockReturnValue({ canViewFinanceVouchers: true });
    mocks.getVouchers.mockResolvedValue({ items: [], totalCount: 0 });
    mocks.getAdjusts.mockResolvedValue({ items: [], totalCount: 0 });
  });

  it('使用提现单业务类型和单号精确过滤凭证，允许返回提现或查看全部凭证', async () => {
    mocks.access.mockReturnValue({
      canViewFinanceVouchers: true,
      canViewWeb3Operations: true,
      canAdminWithdrawals: true,
    });
    mocks.location.mockReturnValue({
      search: `?bizType=withdraw&bizRefId=${withdrawalId.toUpperCase()}`,
    });
    const view = render(vouchers());
    await waitFor(() => expect(mocks.getVouchers).toHaveBeenCalledOnce());
    expect(mocks.getVouchers).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
      expect.any(AbortSignal),
      `?bizType=withdraw&bizRefId=${withdrawalId}`,
    );
    expect(screen.getByRole('link', { name: '返回提现单' })).toHaveAttribute(
      'href',
      withdrawalPath,
    );
    expect(screen.getByRole('link', { name: '查看全部凭证' })).toHaveAttribute(
      'href',
      '/finance/vouchers',
    );

    mocks.location.mockReturnValue({ search: '' });
    view.rerender(vouchers());
    expect(screen.queryByRole('link', { name: '返回提现单' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    fireEvent.mouseDown(
      await screen.findByRole('combobox', { name: '业务单号匹配方式' }),
    );
    fireEvent.click(
      await screen.findByText('等于', {
        selector: '.ant-select-item-option-content',
      }),
    );
    fireEvent.change(screen.getByLabelText('业务单号'), {
      target: { value: 'order' },
    });
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() =>
      expect(mocks.getVouchers).toHaveBeenLastCalledWith(
        expect.objectContaining({
          filters: [
            {
              field: 'bizRefId',
              join: 'and',
              conditions: [{ op: 'eq', value: 'order' }],
            },
          ],
        }),
        expect.any(AbortSignal),
        '',
      ),
    );
  });

  it('凭证查看权限不会额外提供提现单入口', () => {
    mocks.location.mockReturnValue({
      search: `?bizType=withdraw&bizRefId=${withdrawalId}`,
    });
    render(vouchers());
    expect(screen.getByText(`提现单 ${withdrawalId} 的会计凭证`)).toBeTruthy();
    expect(screen.queryByRole('link', { name: '返回提现单' })).toBeNull();
  });

  it('充值单入口只查询该单的充值凭证，并可返回原充值单', async () => {
    mocks.access.mockReturnValue({
      canViewFinanceVouchers: true,
      canViewWeb3Operations: true,
      canViewCollections: true,
    });
    mocks.location.mockReturnValue({
      search: `?bizType=deposit&bizRefId=${withdrawalId.toUpperCase()}`,
    });
    render(vouchers());
    await waitFor(() => expect(mocks.getVouchers).toHaveBeenCalledOnce());
    expect(mocks.getVouchers).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
      expect.any(AbortSignal),
      `?bizType=deposit&bizRefId=${withdrawalId}`,
    );
    expect(screen.getByRole('link', { name: '返回充值单' })).toHaveAttribute(
      'href',
      `/operations/payments?view=deposits&depositId=${withdrawalId}`,
    );
  });

  it('无效单号不显示全部凭证，也不请求凭证详情', () => {
    mocks.location.mockReturnValue({
      search: '?bizType=withdraw&bizRefId=bad-id&voucherId=bogus',
    });
    render(vouchers());
    expect(screen.getByText('提现凭证链接无效')).toBeTruthy();
    expect(screen.queryByRole('link', { name: '返回提现单' })).toBeNull();
    expect(screen.queryByRole('table')).toBeNull();
    expect(mocks.getVouchers).not.toHaveBeenCalled();
    expect(mocks.getVoucher).not.toHaveBeenCalled();
  });

  it('单张提现凭证可返回对应提现单，保留凭证来源查询', async () => {
    mocks.access.mockReturnValue({
      canViewFinanceVouchers: true,
      canViewFinanceBizDocs: true,
      canViewWeb3Operations: true,
      canAdminWithdrawals: true,
    });
    mocks.location.mockReturnValue({ search: '?voucherId=voucher' });
    mocks.getVoucher.mockResolvedValue({
      id: 'voucher',
      voucherNo: 'V-1',
      bizType: 'withdraw',
      bizRefId: withdrawalId,
    });
    render(vouchers());
    expect(mocks.getVoucher).toHaveBeenCalledWith('voucher');
    expect(
      await screen.findByRole('link', { name: '返回提现单' }),
    ).toHaveAttribute('href', withdrawalPath);
    expect(screen.getByRole('link', { name: '查询凭证来源' })).toHaveAttribute(
      'href',
      `/finance/biz-docs?bizRefId=${withdrawalId}`,
    );
  });

  it.each([
    ['canApproveFinanceAdjust', '账簿调账待审批', 'Pending'],
    ['canRejectFinanceAdjust', '账簿调账待审批', 'Pending'],
    ['canSubmitFinanceAdjust', '账簿调账草稿', 'Draft,Rejected'],
    ['canReverseFinanceAdjust', '已过账调账', 'Posted,Reversed'],
  ])(
    '独立的 %s 角色只加载已有权限的调账列表',
    async (permission, label, status) => {
      mocks.access.mockReturnValue({ [permission]: true });
      mocks.location.mockReturnValue({ search: '?voucherId=voucher' });
      render(vouchers());

      expect(screen.getByText(label)).toBeInTheDocument();
      expect(screen.queryByRole('tab')).toBeNull();
      await waitFor(() => expect(mocks.getAdjusts).toHaveBeenCalledOnce());
      expect(mocks.getAdjusts).toHaveBeenCalledExactlyOnceWith(
        expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
        expect.any(AbortSignal),
        `?status=${encodeURIComponent(status)}`,
      );
      expect(mocks.getVouchers).not.toHaveBeenCalled();
      expect(mocks.getVoucher).not.toHaveBeenCalled();
    },
  );

  it.each([
    ['canReverseFinanceAdjust', false],
    ['canReverseFinanceVouchers', true],
  ])('凭证红冲动作按 %s 对应的服务端权限显示', async (permission, visible) => {
    mocks.access.mockReturnValue({
      canViewFinanceVouchers: true,
      [permission]: true,
    });
    mocks.location.mockReturnValue({ search: '' });
    mocks.getVouchers.mockResolvedValue({
      items: [
        {
          id: 'voucher',
          voucherNo: 'V-1',
          status: 'Posted',
          bizType: 'manual-adjust',
        },
      ],
      totalCount: 1,
    });
    render(vouchers());
    await screen.findByText('V-1');
    expect(!!screen.queryByText('红冲')).toBe(visible);
  });

  it('停用财务后仍可审批他人的待审调账，且不需要凭证查看授权', async () => {
    mocks.access.mockReturnValue({ canApproveFinanceAdjust: true });
    mocks.location.mockReturnValue({ search: '' });
    mocks.getAdjusts.mockResolvedValue({
      items: [
        {
          id: 'adjustment',
          adjustNo: 'ADJ-1',
          status: 'Pending',
          amount: 15,
          currency: 'USD',
          summary: '示例',
          creationTime: '2026-12-01T12:01:00Z',
          applicantId: 'other',
          lines: [
            { accountCode: '1001', debit: 15, credit: 0 },
            { accountCode: '2201', debit: 0, credit: 15 },
          ],
        },
      ],
      totalCount: 1,
    });
    render(
      <ModuleAvailabilityContext.Provider
        value={{ version: 1, initialized: true, states: { Finance: false } }}
      >
        {vouchers()}
      </ModuleAvailabilityContext.Provider>,
    );
    expect(screen.getByText('财务工作区已停止受理新调账')).toBeTruthy();
    expect(screen.queryByRole('button', { name: /审\s*批/ })).toBeNull();
    fireEvent.click(await screen.findByRole('button', { name: /详\s*情/ }));
    const entries = await screen.findByRole('table', { name: '调账分录' });
    expect(entries).toHaveTextContent('1001');
    expect(entries).toHaveTextContent('2201');
    fireEvent.click(await screen.findByRole('button', { name: /审\s*批/ }));
    const confirmation = await screen.findByRole('tooltip');
    fireEvent.click(
      within(confirmation).getByRole('button', { name: /确\s*定/ }),
    );
    await waitFor(() =>
      expect(mocks.approveAdjust).toHaveBeenCalledExactlyOnceWith('adjustment'),
    );
    expect(mocks.getVouchers).not.toHaveBeenCalled();
  });

  it.each([
    [true, true, false, false, false],
    [true, false, true, true, false],
    [false, true, true, false, true],
  ])(
    '本人调账分别检查自审和每项操作权限',
    async (approve, reject, own, showApprove, showReject) => {
      mocks.access.mockReturnValue({
        canApproveFinanceAdjust: approve,
        canRejectFinanceAdjust: reject,
        canApproveOwnFinanceAdjust: own,
      });
      mocks.location.mockReturnValue({ search: '' });
      mocks.getAdjusts.mockResolvedValue({
        items: [
          {
            id: 'adjustment',
            adjustNo: 'ADJ-1',
            status: 'Pending',
            amount: 15,
            currency: 'USD',
            summary: '示例',
            creationTime: '2026-12-01T12:01:00Z',
            applicantId: 'operator',
          },
        ],
        totalCount: 1,
      });
      render(vouchers());
      await screen.findByText('ADJ-1');
      fireEvent.click(await screen.findByRole('button', { name: /详\s*情/ }));
      expect(!!screen.queryByRole('button', { name: /^审\s*批$/ })).toBe(
        showApprove,
      );
      expect(!!screen.queryByRole('button', { name: /^驳\s*回$/ })).toBe(
        showReject,
      );
      expect(!!screen.queryByText('本人发起')).toBe(!own);
    },
  );

  it.each(['驳回', '自批'])(
    '打开本人调账驳回表单后收回%s权限，确认框关闭且不恢复',
    async (lost) => {
      const access = {
        canRejectFinanceAdjust: true,
        canApproveOwnFinanceAdjust: true,
        canApproveFinanceAdjust: true,
      };
      mocks.access.mockReturnValue(access);
      mocks.location.mockReturnValue({ search: '' });
      mocks.getAdjusts.mockResolvedValue({
        items: [
          {
            id: 'a',
            adjustNo: 'ADJ-9',
            status: 'Pending',
            amount: 2,
            currency: 'USD',
            applicantId: 'operator',
          },
        ],
        totalCount: 1,
      });
      const view = render(vouchers());
      await screen.findByText('ADJ-9');
      fireEvent.click(await screen.findByRole('button', { name: /详\s*情/ }));
      fireEvent.click(await screen.findByRole('button', { name: /驳\s*回/ }));
      expect(await screen.findByLabelText('驳回意见')).toBeInTheDocument();
      mocks.access.mockReturnValue({
        ...access,
        canRejectFinanceAdjust: lost !== '驳回',
        canApproveOwnFinanceAdjust: lost !== '自批',
      });
      view.rerender(vouchers());
      await waitFor(
        () => expect(screen.queryByLabelText('驳回意见')).toBeNull(),
        { timeout: 2200 },
      );
      mocks.access.mockReturnValue(access);
      view.rerender(vouchers());
      expect(screen.queryByLabelText('驳回意见')).toBeNull();
    },
  );

  it('编辑已存在的账簿调账会保留借贷科目和归属', async () => {
    mocks.access.mockReturnValue({
      canCreateFinanceAdjust: true,
      canViewFinanceVouchers: true,
      canApproveFinanceAdjust: true,
    });
    mocks.location.mockReturnValue({ search: '' });
    mocks.getAdjusts.mockImplementation(async (_input, _signal, scope) =>
      scope === '?status=Pending'
        ? { items: [], totalCount: 0 }
        : {
            items: [
              {
                id: 'adjustment',
                adjustNo: 'ADJ-1',
                status: 'Draft',
                applicantId: 'operator',
                amount: 15,
                currency: 'USD',
                summary: '原摘要',
                debitOwnerType: 'Platform',
                debitOwnerId: '',
                creditOwnerType: 'User',
                creditOwnerId: 'customer',
                lines: [{ accountCode: '1002' }, { accountCode: '2002' }],
              },
            ],
            totalCount: 1,
          },
    );
    render(vouchers());
    await waitFor(() => expect(mocks.getVouchers).toHaveBeenCalledOnce());
    fireEvent.click(screen.getByRole('tab', { name: '账簿调账待审批' }));
    await waitFor(() => expect(mocks.getAdjusts).toHaveBeenCalledOnce());
    fireEvent.click(screen.getByRole('tab', { name: '账簿调账草稿' }));
    const more = await screen.findByRole('button', { name: '更多操作 ADJ-1' });
    expect(screen.queryByText('编辑')).toBeNull();
    fireEvent.click(more);
    fireEvent.click(await screen.findByText('编辑'));
    const dialog = await screen.findByRole('dialog');
    expect(
      within(dialog).getByLabelText('贷方科目编码（可空，默认 3101）'),
    ).toHaveValue('2002');
    const ownerId = within(dialog).getByLabelText('借方 OwnerId');
    expect(ownerId).toHaveValue('');
    const form = ownerId.closest('form');
    if (form) fireEvent.submit(form);
    await waitFor(() =>
      expect(mocks.updateAdjust).toHaveBeenCalledWith(
        'adjustment',
        expect.objectContaining({
          debitAccountCode: '1002',
          currency: 'USD',
          debitOwnerType: 'Platform',
          debitOwnerId: '',
          creditAccountCode: '2002',
          creditOwnerType: 'User',
          creditOwnerId: 'customer',
        }),
      ),
    );
    await waitFor(() => expect(mocks.getAdjusts).toHaveBeenCalledTimes(3));
    expect(mocks.getAdjusts.mock.calls.map((call) => call[2])).toEqual([
      '?status=Pending',
      '?status=Draft%2CRejected',
      '?status=Draft%2CRejected',
    ]);
    expect(mocks.getVouchers).toHaveBeenCalledOnce();
  });
});
