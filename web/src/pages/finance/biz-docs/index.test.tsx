import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { FinBizDocDto } from '@/abp/finance';
import BizDocsPage from './index';

const mocks = vi.hoisted(() => ({
  access: vi.fn(),
  location: vi.fn(),
  list: vi.fn(),
  mockMode: vi.fn(),
}));

vi.mock('@umijs/max', () => ({
  Link: ({ to, children }: { to: string; children: ReactNode }) => (
    <a href={to}>{children}</a>
  ),
  useAccess: mocks.access,
  useLocation: mocks.location,
}));
vi.mock('@/abp/finance', () => ({
  isMock: mocks.mockMode,
}));
vi.mock('@/abp/businessGrid', async (original) => ({
  ...(await original<typeof import('@/abp/businessGrid')>()),
  businessGridQueries: { bizDocs: mocks.list },
}));
const sourceRow: FinBizDocDto = {
  id: 'voucher-1',
  bizType: 'wallet-adjust',
  bizRefId: 'adjustment-1',
  phase: 'increase',
  amount: 5,
  currency: 'USDT',
  status: 'Posted',
  isDemo: false,
  creationTime: '2026-11-13T00:00:00Z',
};

describe('凭证来源查询', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.access.mockReturnValue({ canViewFinanceVouchers: true });
    mocks.location.mockReturnValue({ search: '' });
    mocks.list.mockResolvedValue({ items: [sourceRow], totalCount: 1 });
    mocks.mockMode.mockReturnValue(false);
  });

  it('正式记录用凭证主键打开关联凭证', async () => {
    render(<BizDocsPage />);
    await screen.findByText('adjustment-1');

    expect(screen.getByRole('link', { name: '查看会计凭证' })).toHaveAttribute(
      'href',
      '/finance/vouchers?voucherId=voucher-1',
    );
  });

  it('仅有凭证来源查询权限时隐藏凭证页入口', async () => {
    mocks.access.mockReturnValue({ canViewFinanceBizDocs: true });
    render(<BizDocsPage />);
    await screen.findByText('adjustment-1');

    expect(screen.queryByRole('link', { name: '查看会计凭证' })).toBeNull();
    expect(screen.queryByRole('link', { name: '会计凭证' })).toBeNull();
  });

  it('代理可见范围发生变化时立即卸载旧行，使用新的权限重新查询', async () => {
    const view = render(<BizDocsPage />);
    await screen.findByText('adjustment-1');
    mocks.access.mockReturnValue({
      canViewFinanceVouchers: true,
      canFinanceScopeAgent: true,
    });
    mocks.list.mockResolvedValue({
      items: [{ ...sourceRow, bizRefId: '代理单据' }],
      totalCount: 1,
    });
    view.rerender(<BizDocsPage />);
    expect(screen.queryByText('adjustment-1')).toBeNull();
    await screen.findByText('代理单据');
    expect(mocks.list).toHaveBeenCalledTimes(2);
    expect(screen.queryByRole('columnheader', { name: /代理/ })).toBeNull();
  });

  it('将凭证详情带来的单号预填到查询，单号和业务类型分别传给服务', async () => {
    mocks.location.mockReturnValue({ search: '?bizRefId=payment%2F1' });
    render(<BizDocsPage />);

    await screen.findByText('adjustment-1');
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    await screen.findByRole('dialog');
    expect(screen.queryByRole('combobox', { name: '演示' })).toBeNull();
    fireEvent.mouseDown(
      await screen.findByRole('combobox', { name: '业务类型' }),
    );
    fireEvent.click(
      await screen.findByText('订单收款', {
        selector: '.ant-select-item-option-content',
      }),
    );
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() => expect(mocks.list).toHaveBeenCalledTimes(2));
    const [input, , scope] = mocks.list.mock.lastCall ?? [];
    expect(input.filters).toEqual([
      {
        field: 'bizType',
        join: 'and',
        conditions: [{ op: 'eq', value: 'payment' }],
      },
    ]);
    expect(scope).toBe('?bizRefId=payment%2F1');
  });
});
