import { type MenuDataItem, ProLayout } from '@ant-design/pro-components';
import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import renderSidebarMenu from './PinnedSidebarMenu';

const menuItems: MenuDataItem[] = [
  {
    key: 'business-settings',
    name: '业务设置',
    children: [
      {
        key: 'parameters',
        name: '参数设置',
        children: [{ name: '业务报表', path: '/reports' }],
      },
      {
        key: 'approvals',
        name: '审批设置',
        children: [{ name: '审批流程', path: '/approval-flows' }],
      },
    ],
  },
  {
    key: 'finance',
    name: '财务管理',
    templateKey: 'financial-management',
    children: [{ name: '月度报表', path: '/reports/monthly' }],
  },
];

function sidebar(pathname: string) {
  return (
    <ProLayout
      breakpoint={false}
      collapsed={false}
      disableMobile
      layout="side"
      location={{ pathname }}
      menu={{ locale: false }}
      menuContentRender={(_, menu) => renderSidebarMenu(menu, true)}
      route={{ children: menuItems }}
    />
  );
}

function submenu(name: string) {
  return screen.getByRole('menuitem', { name });
}

describe('sidebar menu expansion', () => {
  it('opens one sibling at a time across regions and within nested menus', () => {
    render(sidebar('/welcome'));

    const settings = submenu('业务设置');
    const finance = submenu('财务管理');
    expect(screen.getByTestId('pinned-sidebar-menu')).toContainElement(finance);

    fireEvent.click(settings);
    fireEvent.click(submenu('参数设置'));
    fireEvent.click(submenu('审批设置'));
    expect(settings).toHaveAttribute('aria-expanded', 'true');
    expect(submenu('参数设置')).toHaveAttribute('aria-expanded', 'false');
    expect(submenu('审批设置')).toHaveAttribute('aria-expanded', 'true');

    fireEvent.click(settings);
    expect(settings).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(settings);
    expect(submenu('审批设置')).toHaveAttribute('aria-expanded', 'false');

    fireEvent.click(finance);
    expect(finance).toHaveAttribute('aria-expanded', 'true');
    expect(settings).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(settings);
    expect(settings).toHaveAttribute('aria-expanded', 'true');
    expect(finance).toHaveAttribute('aria-expanded', 'false');
  });

  it('opens the matched route branch even when a different branch matches its URL prefix', () => {
    const { rerender } = render(sidebar('/reports/monthly'));

    expect(submenu('财务管理')).toHaveAttribute('aria-expanded', 'true');
    expect(submenu('业务设置')).toHaveAttribute('aria-expanded', 'false');

    fireEvent.click(submenu('财务管理'));
    expect(submenu('财务管理')).toHaveAttribute('aria-expanded', 'false');

    rerender(sidebar('/approval-flows'));

    expect(submenu('财务管理')).toHaveAttribute('aria-expanded', 'false');
    expect(submenu('业务设置')).toHaveAttribute('aria-expanded', 'true');
    expect(submenu('审批设置')).toHaveAttribute('aria-expanded', 'true');
  });
});
