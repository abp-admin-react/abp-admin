import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { App } from 'antd';
import { expect, it, vi } from 'vitest';
import DelegationTab from './DelegationTab';

const mock = vi.hoisted(() => ({
  canManageUsers: false,
  querySentDelegations: vi.fn(),
  queryReceivedDelegations: vi.fn(),
  searchUserOptions: vi.fn(),
  createDelegation: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  useAccess: () => ({ canManageUsers: mock.canManageUsers }),
}));
vi.mock('@/abp/accountSecurity', () => mock);
vi.mock('@/abp/identity', () => mock);
vi.mock('@/abp/oidc', () => ({ applyImpersonatedTokens: vi.fn() }));

const panel = () => (
  <App>
    <DelegationTab />
  </App>
);

it('无员工查询权时保留本人记录，只在获得查询权后允许选择可见员工进行委托', async () => {
  mock.queryReceivedDelegations.mockResolvedValue({ items: [], totalCount: 0 });
  mock.querySentDelegations.mockResolvedValue({
    items: [
      {
        id: 'previous',
        targetUserName: null,
        targetUserId: null,
        startTime: '2026-01-01T00:00:00Z',
        endTime: '2026-01-08T00:00:00Z',
      },
    ],
    totalCount: 1,
  });
  mock.searchUserOptions.mockResolvedValue({
    items: [{ id: 'staff', nickname: '小林', userName: 'safe-login' }],
  });
  const view = render(panel());
  await screen.findByText('员工不可见');
  expect(screen.getByText('删除')).toBeVisible();
  expect(screen.queryByRole('combobox', { name: '被委托人' })).toBeNull();
  expect(screen.queryByText('委托 7 天')).toBeNull();
  expect(mock.searchUserOptions).not.toHaveBeenCalled();
  mock.canManageUsers = true;
  view.rerender(panel());
  const picker = screen.getByRole('combobox', { name: '被委托人' });
  fireEvent.mouseDown(picker);
  fireEvent.change(picker, { target: { value: '小林' } });
  fireEvent.click(await screen.findByText('小林 (staff)'));
  fireEvent.click(screen.getByText('委托 7 天'));
  await waitFor(() =>
    expect(mock.createDelegation).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ targetUserId: 'staff' }),
    ),
  );
  mock.canManageUsers = false;
  view.rerender(panel());
  expect(screen.queryByRole('combobox', { name: '被委托人' })).toBeNull();
  expect(screen.getByText('员工不可见')).toBeVisible();
});
