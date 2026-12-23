import { type MenuDataItem, ProLayout } from '@ant-design/pro-components';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import renderSidebarMenu, { compactSidebar } from './SidebarMenu';

const menuItems: MenuDataItem[] = [
  {
    key: 'business-settings',
    name: '业务设置',
    children: [
      {
        key: 'parameters',
        name: '参数设置',
        children: [
          { name: '业务报表', path: '/reports' },
          { name: '工作时段', path: '/hours' },
        ],
      },
      {
        key: 'approvals',
        name: '审批设置',
        children: [
          { name: '审批流程', path: '/approval-flows' },
          { name: '审批记录', path: '/approvals' },
        ],
      },
    ],
  },
  {
    key: 'finance',
    name: '财务管理',
    templateKey: 'financial-management',
    children: [
      { name: '月度报表', path: '/reports/monthly' },
      { name: '调账', path: '/adjustments' },
    ],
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
      menuContentRender={(_, menu) => renderSidebarMenu(menu)}
      route={{ children: menuItems }}
    />
  );
}

function submenu(name: string) {
  return screen.getByRole('menuitem', { name });
}

describe('sidebar menu expansion', () => {
  it('运维的默认成对入口直接展开，改名或增加子项的目录仍按配置显示', () => {
    const jobs = [
      { templateKey: 'background-jobs', path: '/system/background-jobs' },
      { templateKey: 'scheduled-jobs', path: '/system/scheduled-jobs' },
    ];
    const tasks = { templateKey: 'jobs', children: jobs };
    const tools = { name: '项目工具', path: '/tools' };
    const project = { ...tasks, locale: false as const, name: '我的任务' };
    const extension = { ...tasks, children: [...jobs, tools] };
    const tree = [{ templateKey: 'system', children: [tasks, tools] }];
    expect(compactSidebar(tree)[0].children).toEqual([...jobs, tools]);
    expect(tree[0].children[0]).toBe(tasks);
    for (const custom of [project, extension]) {
      const system = { templateKey: 'system', children: [custom, tools] };
      expect(compactSidebar([system])[0].children).toEqual([custom, tools]);
    }
  });

  it('只压缩展示树，隐藏项不占位，不改写原始菜单，登录与安全保留当前地址', () => {
    const leaf = { key: 'voucher', path: '/vouchers', name: '会计凭证' };
    const nodes = [
      {
        key: 'funds',
        name: '资金',
        icon: 'fund',
        children: [
          {
            key: 'accounting',
            name: '会计',
            path: '/finance',
            runtimeMenu: true,
            children: [
              leaf,
              { name: '隐藏', path: '/hidden', hideInMenu: true },
            ],
          },
        ],
      },
      {
        key: 'security',
        name: '登录与安全',
        templateKey: 'openiddict',
        children: [
          {
            key: 'sessions',
            templateKey: 'identity-sessions',
            path: '/sessions',
          },
          { key: 'logs', templateKey: 'identity-security-logs', path: '/logs' },
        ],
      },
    ];
    const compact = compactSidebar(nodes, ['security', 'logs']);
    expect(compact).toMatchObject([
      { ...leaf, icon: 'fund' },
      { name: '登录与安全', path: '/logs', key: 'logs' },
    ]);
    expect(compactSidebar(nodes)[1].path).toBe('/sessions');
    expect(nodes[1].children).toHaveLength(2);
    expect(nodes[0].children[0]).toMatchObject({ name: '会计' });
  });

  it.each([false, true])(
    '单一可见终点直接作为可选中菜单，不保留上级目录（收起 %s）',
    async (collapsed) => {
      render(
        <ProLayout
          breakpoint={false}
          collapsed={collapsed}
          disableMobile
          layout="side"
          location={{ pathname: '/members' }}
          menu={{ locale: false }}
          menuContentRender={(_, menu) => renderSidebarMenu(menu)}
          route={{
            children: [
              {
                name: '业务',
                key: 'biz',
                runtimeMenu: true,
                children: [
                  {
                    key: 'nested',
                    name: '客户',
                    runtimeMenu: true,
                    children: [{ name: '会员管理', path: '/members' }],
                  },
                ],
              },
            ],
          }}
        />,
      );
      const item = await screen.findByRole('menuitem');
      expect(item).toHaveTextContent('会员管理');
      expect(item).not.toHaveAttribute('aria-haspopup');
      expect(
        screen.getByRole('navigation', { name: '主菜单' }),
      ).toContainElement(item);
      await waitFor(() => expect(item).toHaveClass('ant-menu-item-selected'));
      expect(screen.queryByText('业务')).toBeNull();
      expect(screen.queryByText('客户')).toBeNull();
    },
  );

  it('只渲染一棵菜单，同层目录每次只展开一个', async () => {
    render(sidebar('/welcome'));

    const settings = await screen.findByRole('menuitem', { name: '业务设置' });
    const finance = submenu('财务管理');
    const nav = screen.getByRole('navigation', { name: '主菜单' });
    expect(nav).toContainElement(settings);
    expect(nav).toContainElement(finance);
    expect(settings.closest('ul')).toBe(finance.closest('ul'));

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
    await waitFor(() =>
      expect(finance).toHaveAttribute('aria-expanded', 'false'),
    );
  });

  it('opens the matched route branch even when a different branch matches its URL prefix', async () => {
    const { rerender } = render(sidebar('/reports/monthly'));

    await waitFor(() =>
      expect(submenu('财务管理')).toHaveAttribute('aria-expanded', 'true'),
    );
    expect(submenu('业务设置')).toHaveAttribute('aria-expanded', 'false');

    fireEvent.click(submenu('财务管理'));
    expect(submenu('财务管理')).toHaveAttribute('aria-expanded', 'false');

    rerender(sidebar('/approval-flows'));

    await screen.findByRole('menuitem', { name: '审批设置', expanded: true });
    expect(submenu('财务管理')).toHaveAttribute('aria-expanded', 'false');
    expect(submenu('业务设置')).toHaveAttribute('aria-expanded', 'true');
  });
});
