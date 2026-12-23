import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { expect, it, vi } from 'vitest';
import { queryMembers } from '@/abp/members';
import MembersPage from './index';

let canManageUsers = false;
let dataScopeVersion = 'department';
vi.mock('@umijs/max', () => ({
  useAccess: () => ({ canViewMembers: true, canManageUsers }),
  useSearchParams: () => [new URLSearchParams()],
  useModel: () => ({ initialState: { dataScopeVersion } }),
  Link: ({ to, children }: { to: string; children: ReactNode }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock('@/hooks/useMenuPaths', () => ({
  useMenuPaths: () => new Set(['/administration/identity/users']),
}));
vi.mock('@/abp/members', () => ({ queryMembers: vi.fn() }));
vi.mock('@/requestErrorConfig', () => ({ isNotFound: vi.fn() }));

it.each([true, false])(
  '会员和关联员工各自使用独立标识，员工目录权限为 %s',
  async (allowed) => {
    canManageUsers = allowed;
    dataScopeVersion = 'department';
    const member = {
      id: 'cafebeef-0000-4000-8000-000000000001',
      nickname: '会员甲',
      maskedEmail: 'm***@example.test',
      isEnabled: true,
      creationTime: '2026-12-20T00:00:00Z',
      version: '1',
      isLinked: true,
      employeeId: allowed ? 'cafebeef-0000-4000-8000-000000000002' : null,
      employeeDisplayName: allowed ? '员工乙' : null,
    };
    vi.mocked(queryMembers).mockResolvedValue({
      items: [member],
      totalCount: 1,
    });
    const page = () => (
      <ConfigProvider theme={{ token: { motion: false } }}>
        <App>
          <MembersPage />
        </App>
      </ConfigProvider>
    );
    const view = render(page());
    const memberButton = await screen.findByRole('button', { name: '会员甲' });
    expect(screen.queryByRole('button', { name: /刷\s*新/ })).toBeNull();
    fireEvent.click(memberButton);
    const details = within(await screen.findByRole('dialog'));
    await waitFor(() =>
      expect(details.getByTitle(`会员甲 · ${member.id}`)).toBeVisible(),
    );
    expect(
      details.getByRole('button', { name: '复制会员 ID（会员甲）' }),
    ).toBeVisible();
    expect(details.getByText('正常')).toBeVisible();
    if (allowed) {
      expect(details.getByRole('link', { name: '查看员工' })).toHaveAttribute(
        'href',
        `/administration/identity/users?employeeId=${member.employeeId}`,
      );
      expect(details.getByTitle(`员工乙 · ${member.employeeId}`)).toBeVisible();
      expect(
        details.getByRole('button', { name: '复制员工 ID（员工乙）' }),
      ).toBeVisible();
      vi.mocked(queryMembers).mockResolvedValue({
        items: [{ ...member, employeeId: null, employeeDisplayName: null }],
        totalCount: 1,
      });
      dataScopeVersion = 'self';
      view.rerender(page());
      await screen.findByText('已关联');
      expect(screen.queryByRole('dialog')).toBeNull();
      expect(screen.queryByText('员工乙')).toBeNull();
      expect(screen.queryByRole('link', { name: /查看员工/ })).toBeNull();
    } else {
      expect(details.queryByText('员工乙')).toBeNull();
      expect(details.queryByRole('button', { name: /复制员工 ID/ })).toBeNull();
      expect(screen.queryByRole('link', { name: /查看员工/ })).toBeNull();
    }
  },
);
