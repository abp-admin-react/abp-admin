import { fireEvent, render, screen, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { describe, expect, it, vi } from 'vitest';
import type {
  PermissionGroup,
  RolePermissionMenu,
  RolePermissionUsage,
} from '@/abp/permissions';
import {
  voucherPermissionDescription,
  VoucherPermissionNotice,
} from '@/pages/finance/vouchers/rolePermissionNotice';
import RolePermissionEditorBody from './RolePermissionEditorBody';
import { buildPermissionNavigation } from './rolePermissionNavigation';

const orderGroups: PermissionGroup[] = [
  {
    name: 'Orders',
    displayName: '订单管理',
    permissions: [
      { name: 'Orders', displayName: '查看订单', isGranted: false },
      {
        name: 'Orders.Edit',
        displayName: '编辑订单',
        parentName: 'Orders',
        isGranted: false,
      },
      {
        name: 'Orders.Details',
        displayName: '查看订单明细',
        parentName: 'Orders',
        isGranted: true,
      },
      {
        name: 'Orders.Export',
        displayName: '导出订单',
        parentName: 'Orders',
        isGranted: true,
        isEditable: false,
      },
      {
        name: 'Orders.Cancel',
        displayName: '取消订单',
        parentName: 'Orders',
        isGranted: false,
        isEditable: false,
      },
    ],
  },
  {
    name: 'Settings',
    displayName: '系统设置',
    permissions: [
      { name: 'Settings.View', displayName: '查看设置', isGranted: true },
    ],
  },
];

const finance = (
  viewGranted: boolean,
  viewEditable = true,
): PermissionGroup[] => [
  {
    name: 'Finance',
    displayName: '台账',
    permissions: [
      {
        name: 'Finance.Voucher.View',
        displayName: '查看凭证',
        isGranted: viewGranted,
        isEditable: viewEditable,
      },
      {
        name: 'Finance.Voucher.Reverse',
        displayName: '红冲凭证',
        parentName: 'Finance.Voucher.View',
        isGranted: false,
      },
    ],
  },
];

const checkbox = (name: string) => screen.getByRole('checkbox', { name });
const button = (name: string) => screen.getByRole('button', { name });

function renderBody(
  groups = orderGroups,
  initialChanges = new Map<string, boolean>(),
  menus?: RolePermissionMenu[],
  usageList?: RolePermissionUsage[],
) {
  const onChange = vi.fn();
  const titles: Record<string, string> = {
    'menu.navigation.financial-management': '财务管理',
  };
  const usages =
    usageList && new Map(usageList.map((usage) => [usage.name, usage]));
  const permissions = new Map(
    groups.flatMap((group) =>
      group.permissions.map((p) => [p.name, p] as const),
    ),
  );
  const navigation =
    menus &&
    buildPermissionNavigation(
      groups,
      menus,
      (key, fallback) => titles[key] ?? fallback,
      true,
      true,
      usages,
    );
  const editor = (changes: ReadonlyMap<string, boolean>) => (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <RolePermissionEditorBody
        groups={groups}
        navigation={navigation}
        usages={usages}
        fallbackDescription={voucherPermissionDescription}
        changes={changes}
        disabled={false}
        onChange={onChange}
      >
        <VoucherPermissionNotice
          permissions={permissions}
          changes={changes}
          disabled={false}
          onChange={onChange}
        />
      </RolePermissionEditorBody>
    </ConfigProvider>
  );
  const view = render(editor(initialChanges));
  return {
    onChange,
    setChanges: (changes: ReadonlyMap<string, boolean>) =>
      view.rerender(editor(changes)),
  };
}

function menu(
  id: string,
  title: string,
  permissionNames: string[],
  children: RolePermissionMenu[] = [],
  templateKey: string | null = null,
): RolePermissionMenu {
  return {
    id,
    title,
    permissionNames,
    children,
    templateKey,
    name: null,
    path: null,
    icon: null,
    isCustomTitle: templateKey === null,
  };
}

describe('角色功能权限编辑区', () => {
  it('沿侧栏目录层级和置底次序显示权限，子权限跟随实际菜单绑定', () => {
    renderBody(orderGroups, new Map(), [
      menu(
        'finance',
        '资金与财务',
        [],
        [menu('finance-report', '财务分析', ['Orders.Details'])],
        'financial-management',
      ),
      menu(
        'biz',
        '业务中心',
        [],
        [
          menu(
            'sales',
            '销售业务',
            [],
            [menu('orders', '零售订单', ['Orders'])],
          ),
          menu('shortcut', '快捷入口', []),
        ],
      ),
    ]);
    const nav = within(screen.getByLabelText('功能权限菜单'));
    expect(
      nav
        .getAllByText(/业务中心|财务管理/)
        .map((element) => element.textContent),
    ).toEqual(['业务中心', '财务管理']);
    expect(nav.queryByText('快捷入口')).not.toBeInTheDocument();
    fireEvent.click(nav.getByLabelText(/零售订单，已授权/));
    expect(
      screen.getByRole('heading', { name: '业务中心 › 销售业务 › 零售订单' }),
    ).toBeVisible();
    expect(checkbox('编辑订单')).toBeInTheDocument();
    expect(
      screen.queryByRole('checkbox', { name: '查看订单明细' }),
    ).not.toBeInTheDocument();
    fireEvent.click(nav.getByLabelText(/财务分析，已授权/));
    expect(checkbox('查看订单明细')).toBeChecked();
    fireEvent.click(nav.getByLabelText(/系统设置，已授权/));
    expect(screen.getByRole('heading', { name: '系统设置' })).toBeVisible();
    expect(checkbox('查看设置')).toBeChecked();
  });

  it('精确匹配模块声明的菜单，隐藏的操作按声明归类，第三方权限按原组保留', () => {
    renderBody(
      orderGroups,
      new Map(),
      [menu('orders', '订单页', ['Orders'])],
      [
        {
          name: 'Orders.Edit',
          section: '订单维护接口',
          description: '更新订单信息',
          individualOnly: false,
        },
      ],
    );
    expect(checkbox('查看订单')).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
    expect(screen.queryByRole('checkbox', { name: '查看订单明细' })).toBeNull();
    fireEvent.click(screen.getByLabelText(/订单维护接口，已授权/));
    expect(checkbox('编辑订单')).toHaveAccessibleDescription('更新订单信息');
    fireEvent.click(screen.getByLabelText(/订单管理，已授权/));
    expect(checkbox('查看订单明细')).toBeChecked();
    expect(screen.queryByText('未关联菜单')).toBeNull();
  });

  it('高影响操作仅接受单项修改，批量授予和撤销均跳过', () => {
    const usages = ['Orders.Edit', 'Orders.Details'].map((name) => ({
      name,
      section: '订单审批',
      description: '影响当前订单审批',
      individualOnly: true,
    }));
    const { onChange } = renderBody(
      orderGroups,
      new Map(),
      [menu('orders', '订单页', ['Orders', 'Orders.Edit', 'Orders.Details'])],
      usages,
    );
    fireEvent.click(button('授予此菜单 1 项'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: true },
    ]);
    expect(button('撤销此菜单 0 项')).toBeDisabled();
    expect(checkbox('编辑订单')).toHaveAccessibleDescription(
      /需单独勾选或撤销/,
    );
    fireEvent.click(checkbox('查看订单明细'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders.Details', isGranted: false },
    ]);
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '影响当前订单审批' },
    });
    expect(screen.getAllByRole('checkbox')).toHaveLength(2);
    fireEvent.click(checkbox('编辑订单'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders.Edit', isGranted: true },
    ]);
  });

  it('不同模块给接口分组使用同名译文时，批量操作仍限于所选模块', () => {
    const groups = [
      {
        name: 'Ordering',
        displayName: '订单',
        permissions: [
          {
            name: 'Ordering.Manage',
            displayName: '管理订单',
            isGranted: false,
          },
        ],
      },
      {
        name: 'Shipping',
        displayName: '物流',
        permissions: [
          { name: 'Shipping.Manage', displayName: '管理配送', isGranted: true },
        ],
      },
    ];
    const usages = groups.map(({ permissions }) => ({
      name: permissions[0].name,
      section: '管理接口',
      description: '',
      individualOnly: false,
    }));
    const { onChange } = renderBody(groups, new Map(), [], usages);
    expect(
      screen.getByRole('heading', { name: '管理接口（订单）' }),
    ).toBeVisible();
    expect(screen.queryByRole('checkbox', { name: '管理配送' })).toBeNull();
    fireEvent.click(button('授予本组 1 项'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Ordering.Manage', isGranted: true },
    ]);
    fireEvent.click(screen.getByLabelText(/管理接口（物流），已授权/));
    expect(checkbox('管理配送')).toBeChecked();
    expect(button('授予本组 0 项')).toBeDisabled();
    fireEvent.click(button('撤销本组 1 项'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Shipping.Manage', isGranted: false },
    ]);
  });

  it('两个菜单共享同一授权，草稿视图和全局检索按权限去重', () => {
    const view = renderBody(orderGroups, new Map(), [
      menu('a', '营业订单', ['Orders']),
      menu('b', '订单查询入口', ['Orders']),
    ]);
    fireEvent.click(checkbox('编辑订单'));
    expect(view.onChange).toHaveBeenLastCalledWith([
      { name: 'Orders.Edit', isGranted: true },
    ]);
    view.setChanges(new Map([['Orders.Edit', true]]));
    fireEvent.click(screen.getByLabelText(/订单查询入口，已授权/));
    expect(checkbox('编辑订单')).toBeChecked();
    expect(screen.getAllByText('同时关联 2 个菜单').length).toBeGreaterThan(0);
    const detail = screen.getAllByText('同时关联 2 个菜单')[0];
    fireEvent.click(detail);
    expect(
      within(detail.parentElement as HTMLElement).getByText('营业订单'),
    ).toBeVisible();
    expect(
      within(detail.parentElement as HTMLElement).getByText('订单查询入口'),
    ).toBeVisible();
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '订单查询入口 编辑订单' },
    });
    expect(screen.getAllByRole('checkbox', { name: '编辑订单' })).toHaveLength(
      1,
    );
    fireEvent.click(screen.getByRole('radio', { name: '本次改动' }));
    expect(screen.getAllByRole('checkbox', { name: '编辑订单' })).toHaveLength(
      1,
    );
  });

  it('权限列表在独立滚动区内，勾选不改列表容器角色', () => {
    renderBody();
    expect(screen.getByRole('region', { name: '功能权限' })).toBeVisible();
    fireEvent.click(checkbox('查看订单'));
    expect(screen.getByRole('region', { name: '功能权限' })).toBeVisible();
  });

  it('列表只显示中文名称，权限代码仅用于搜索', () => {
    const { onChange } = renderBody();
    expect(checkbox('编辑订单')).toBeInTheDocument();
    expect(screen.queryByText('Orders.Edit')).toBeNull();
    expect(screen.queryByText('Orders.Details')).toBeNull();

    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: 'Orders.Edit' },
    });
    expect(checkbox('编辑订单')).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: '查看订单' })).toBeNull();
    expect(onChange).not.toHaveBeenCalled();
  });

  it('提交搜索只保留当前筛选和草稿', () => {
    const { onChange } = renderBody();
    const search = screen.getByRole('form', { name: '功能权限筛选' });
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: 'Orders.Edit' },
    });
    expect(fireEvent.submit(search)).toBe(false);
    expect(screen.getByRole('searchbox')).toHaveValue('Orders.Edit');
    expect(checkbox('编辑订单')).toBeInTheDocument();
    expect(onChange).not.toHaveBeenCalled();
  });
  it('批量操作只提交本组可编辑且状态变化的权限', () => {
    const { onChange } = renderBody(
      orderGroups,
      new Map([
        ['Orders.Edit', true],
        ['Settings.View', false],
      ]),
    );

    fireEvent.click(button('授予本组 1 项'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: true },
    ]);

    fireEvent.click(button('撤销本组 2 项'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders.Edit', isGranted: false },
      { name: 'Orders.Details', isGranted: false },
    ]);
    expect(checkbox('导出订单')).toBeChecked();
    expect(checkbox('取消订单')).not.toBeChecked();
  });

  it('权限展开和折叠只改变可见项', () => {
    const { onChange } = renderBody();
    expect(checkbox('编辑订单')).toBeInTheDocument();

    fireEvent.click(button('折叠查看订单子权限'));
    expect(button('展开查看订单子权限')).toHaveAttribute(
      'aria-expanded',
      'false',
    );
    expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
    expect(checkbox('查看订单')).not.toBeChecked();

    fireEvent.click(button('展开查看订单子权限'));
    expect(checkbox('编辑订单')).not.toBeChecked();
    expect(checkbox('查看订单明细')).toBeChecked();
    expect(onChange).not.toHaveBeenCalled();
  });

  it('已授权筛选采用保存状态，保留将取消及锁定项', () => {
    renderBody(
      orderGroups,
      new Map([
        ['Orders', true],
        ['Orders.Details', false],
      ]),
    );

    fireEvent.click(screen.getByRole('radio', { name: '已授权' }));
    expect(screen.queryByRole('checkbox', { name: '查看订单' })).toBeNull();
    expect(checkbox('查看订单明细')).not.toBeChecked();
    expect(screen.getByText('将取消')).toBeVisible();
    expect(checkbox('导出订单')).toBeDisabled();
  });

  it('红冲需要查看凭证，只有点击补选才修改查看权限', () => {
    const { onChange, setChanges } = renderBody(finance(false));

    fireEvent.click(checkbox('红冲凭证'));
    expect(onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Finance.Voucher.Reverse', isGranted: true },
    ]);
    setChanges(new Map([['Finance.Voucher.Reverse', true]]));
    expect(screen.getByRole('alert')).toHaveTextContent('查看凭证');
    expect(screen.queryByText('Finance.Voucher.View')).toBeNull();
    expect(checkbox('查看凭证')).not.toBeChecked();

    fireEvent.click(button('同时授予查看凭证'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Finance.Voucher.View', isGranted: true },
    ]);
  });

  it.each([
    {
      description: '角色已有查看权限',
      granted: true,
      editable: true,
      pendingView: false,
    },
    {
      description: '查看权限已在草稿里',
      granted: false,
      editable: true,
      pendingView: true,
    },
    {
      description: '查看权限被锁定',
      granted: false,
      editable: false,
      pendingView: false,
    },
  ])('$description时隐藏补选操作', ({ granted, editable, pendingView }) => {
    const changes = new Map([['Finance.Voucher.Reverse', true]]);
    if (pendingView) changes.set('Finance.Voucher.View', true);
    const { onChange } = renderBody(finance(granted, editable), changes);

    expect(screen.getByRole('alert')).toHaveTextContent('查看凭证');
    expect(screen.queryByText('Finance.Voucher.View')).toBeNull();
    expect(
      screen.queryByRole('button', { name: '同时授予查看凭证' }),
    ).toBeNull();
    expect(onChange).not.toHaveBeenCalled();
  });
});
