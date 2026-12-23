import { render, screen } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import CurrentPageAccess from './index';

let allowed = true;
let scope = 'all';
let tenant: string | undefined;
let menuRevision = 1;
vi.mock('@umijs/max', () => ({
  Link: () => null,
  Outlet: () => <div>已恢复页面</div>,
  useModel: () => ({
    initialState: {
      dataScopeVersion: scope,
      currentTenant: { id: tenant },
      menuRevision,
    },
  }),
  useSelectedRoutes: () => [
    { route: {} },
    { route: { access: 'canManageUsers' } },
  ],
  useAccess: () => ({ canManageUsers: allowed }),
  useLocation: () => ({ pathname: '/welcome', search: '', hash: '' }),
  useIntl: () => ({ formatMessage: vi.fn() }),
}));
vi.mock('@/components/RealTimeConnection', () => ({
  default: () => <div>实时连接</div>,
}));
vi.mock('@/components/ImpersonationBanner', () => ({
  default: () => <div>返回我的身份</div>,
}));
vi.mock('@/components/IdleSessionWatcher', () => ({ default: () => null }));

it('unmounts the current page on revocation and restores access without navigation', () => {
  const page = <div>旧记录</div>;
  allowed = true;
  const view = render(<CurrentPageAccess>{page}</CurrentPageAccess>);
  const original = screen.getByText('旧记录');
  const connection = screen.getByText('实时连接');
  allowed = false;
  view.rerender(<CurrentPageAccess>{page}</CurrentPageAccess>);
  expect(original).not.toBeInTheDocument();
  expect(screen.queryByRole('tab')).not.toBeInTheDocument();
  expect(screen.getByText('403')).toBeInTheDocument();
  expect(screen.getByText('返回我的身份')).toBeInTheDocument();
  allowed = true;
  view.rerender(<CurrentPageAccess>{page}</CurrentPageAccess>);
  expect(screen.getByText('旧记录')).not.toBe(original);
  expect(screen.getByRole('tab', { name: '工作台' })).toHaveAttribute(
    'aria-selected',
    'true',
  );
  expect(screen.getByText('实时连接')).toBe(connection);
});

it('keeps the subscription even when the first visit is denied', () => {
  allowed = false;
  const view = render(<CurrentPageAccess />);
  const connection = screen.getByText('实时连接');
  expect(screen.queryByText('已恢复页面')).not.toBeInTheDocument();
  allowed = true;
  view.rerender(<CurrentPageAccess />);
  const original = screen.getByText('已恢复页面');
  scope = 'self';
  view.rerender(<CurrentPageAccess />);
  expect(screen.getByText('已恢复页面')).not.toBe(original);
  expect(screen.getByText('实时连接')).toBe(connection);
});

it('菜单修订和租户切换只重建工作区，保持权限订阅组件挂载', () => {
  allowed = true;
  const view = render(<CurrentPageAccess />);
  const connection = screen.getByText('实时连接');
  const before = screen.getByRole('tab');
  menuRevision++;
  view.rerender(<CurrentPageAccess />);
  const after = screen.getByRole('tab');
  expect(after).not.toBe(before);
  tenant = 'new-tenant';
  view.rerender(<CurrentPageAccess />);
  expect(screen.getByRole('tab')).not.toBe(after);
  expect(screen.getByText('实时连接')).toBe(connection);
});
