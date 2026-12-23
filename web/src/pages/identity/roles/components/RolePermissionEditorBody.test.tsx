import { fireEvent, render, screen, within } from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { describe, expect, it, vi } from 'vitest';
import type {
  PermissionGroup,
  RolePermissionMenu,
  RolePermissionUsage,
} from '@/abp/permissions';
import {
  VoucherPermissionNotice,
  voucherPermissionDescription,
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

const leaves = () =>
  screen.queryAllByRole('checkbox').filter((el) => el.hasAttribute('name'));
const checkbox = (name: string) => screen.getByRole('checkbox', { name });
const button = (name: string) => screen.getByRole('button', { name });
const branch = (name: string) => within(screen.getByRole('group', { name }));
const ordinaryOrders = orderGroups[0].permissions.map(({ name }) => ({
  name,
  section: '订单管理',
  description: '',
  individualOnly: false,
}));

function renderBody(
  groups = orderGroups,
  initialChanges = new Map<string, boolean>(),
  menus?: RolePermissionMenu[],
  usageList?: RolePermissionUsage[],
  initialMenuId?: string,
  readOnly = false,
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
  const navigation = buildPermissionNavigation(
    groups,
    menus,
    (key, fallback) => titles[key] ?? fallback,
    true,
    usages,
  );
  const editor = (changes: ReadonlyMap<string, boolean>) => (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <RolePermissionEditorBody
        groups={groups}
        initialMenuId={initialMenuId}
        navigation={navigation}
        usages={usages}
        fallbackDescription={voucherPermissionDescription}
        changes={changes}
        readOnly={readOnly}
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
  it('内置管理员查看用户资金时，父级保留禁用的半选框，跨菜单引用不重复计数', () => {
    const { onChange } = renderBody(
      finance(true, false),
      new Map(),
      [
        menu(
          'finance',
          '资金与财务',
          [],
          [
            menu(
              'balance',
              '用户资金',
              [],
              [
                menu('a', '调账', [
                  'Finance.Voucher.View',
                  'Finance.Voucher.Reverse',
                ]),
                menu('b', '查询', ['Finance.Voucher.View']),
              ],
            ),
          ],
        ),
      ],
      undefined,
      undefined,
      true,
    );
    const parent = checkbox('选择资金与财务 › 用户资金下的权限');
    expect(parent).toBeDisabled();
    expect(parent).toBePartiallyChecked();
    expect(
      screen.getByRole('heading', { name: '资金与财务 › 用户资金' }),
    ).toHaveTextContent('1 / 2');
    expect(checkbox('选择资金与财务下的权限')).toBePartiallyChecked();
    fireEvent.click(parent);
    fireEvent.click(button('用户资金'));
    expect(parent).toBePartiallyChecked();
    expect(onChange).not.toHaveBeenCalled();
  });

  it('长菜单先展示分组，展开单页、全部展开和按名称搜索都不触发授权', () => {
    const permissions = Array.from({ length: 30 }, (_, i) => ({
      name: `Order${i}`,
      displayName: `查看订单${i}`,
      isGranted: false,
    }));
    const { onChange } = renderBody(
      [{ name: 'Orders', displayName: '订单管理', permissions }],
      new Map(),
      [
        menu(
          'work',
          '业务',
          [],
          permissions.map(({ name }) => menu(name, name, [name])),
        ),
      ],
    );
    expect(leaves()).toHaveLength(0);
    expect(checkbox('选择业务下的权限')).toBeEnabled();
    fireEvent.click(screen.getByLabelText(/Order10，已授权/));
    expect(leaves()).toEqual([checkbox('查看订单10')]);
    fireEvent.click(button('全部展开'));
    expect(leaves()).toHaveLength(30);
    fireEvent.click(screen.getByLabelText(/Order10，已授权/));
    expect(leaves()).toHaveLength(29);
    expect(screen.queryByRole('checkbox', { name: '查看订单10' })).toBeNull();
    fireEvent.change(screen.getByLabelText('搜索权限'), {
      target: { value: '查看订单20' },
    });
    expect(leaves()).toEqual([checkbox('查看订单20')]);
    expect(onChange).not.toHaveBeenCalled();
  });

  it('全选菜单权限只改变可批量的主项，保留个人勾选、锁定项和未关联权限', () => {
    const { onChange, setChanges } = renderBody(
      orderGroups,
      new Map(),
      [
        menu('orders', '订单', [
          'Orders',
          'Orders.Edit',
          'Orders.Cancel',
          'Orders.Export',
        ]),
        menu('shipping', '配送', ['Orders.Details', 'Orders']),
      ],
      ordinaryOrders.map((entry) => ({
        ...entry,
        individualOnly: entry.name === 'Orders.Edit',
      })),
    );
    const all = checkbox('全选菜单权限');
    expect(all).toBePartiallyChecked();
    fireEvent.click(all);
    expect(onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Orders', isGranted: true },
    ]);
    setChanges(new Map([['Orders', true]]));
    expect(all).toBeChecked();
    expect(checkbox('编辑订单')).not.toBeChecked();
    expect(checkbox('取消订单')).toBeDisabled();
    fireEvent.click(all);
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: false },
      { name: 'Orders.Details', isGranted: false },
    ]);
    fireEvent.change(screen.getByLabelText('搜索权限'), {
      target: { value: '订单' },
    });
    expect(screen.queryByRole('checkbox', { name: '全选菜单权限' })).toBeNull();
    expect(
      screen.queryByRole('checkbox', { name: '选择订单下的权限' }),
    ).toBeNull();
    expect(onChange).toHaveBeenCalledTimes(2);
  });

  it('单项页面随目录展开即可勾选，无须重复展开，勾选后再点直接取消', () => {
    const { onChange, setChanges } = renderBody(
      [
        {
          name: 'Reports',
          displayName: '报表',
          permissions: [
            {
              name: 'Report',
              displayName: '报表查询（只读）',
              isGranted: false,
            },
          ],
        },
      ],
      new Map(),
      [menu('biz', '业务中心', [], [menu('reports', '报表查询', ['Report'])])],
    );
    fireEvent.click(button('全部收起'));
    expect(leaves()).toHaveLength(0);
    fireEvent.click(button('业务中心'));
    expect(onChange).not.toHaveBeenCalled();
    const report = checkbox('报表查询（只读）');
    fireEvent.click(report);
    expect(onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Report', isGranted: true },
    ]);
    setChanges(new Map([['Report', true]]));
    expect(report).toBeChecked();
    expect(screen.queryByText(/将授予|撤回|本次改动 ·/)).toBeNull();
    fireEvent.click(report);
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Report', isGranted: false },
    ]);
    expect(onChange).toHaveBeenCalledTimes(2);
  });

  it('菜单入口单独勾选，必须项和任选项同时满足才更新提示和已选项计数', () => {
    const { onChange, setChanges } = renderBody(
      orderGroups,
      new Map(),
      [
        menu('setting', '偏好', ['Settings.View']),
        {
          ...menu('orders', '订单页', ['Orders']),
          visibility: {
            requiredPermissionName: 'Orders',
            anyPermissionNames: ['Orders.Edit', 'Orders.Cancel'],
            hasOtherConditions: false,
          },
        },
      ],
      undefined,
      'orders',
    );
    expect(screen.getByRole('heading', { name: '订单页' })).toBeVisible();
    expect(screen.queryByText(/菜单显示|页面操作|入口条件|必选 ·/)).toBeNull();
    fireEvent.click(button('权限说明'));
    expect(screen.getByText('必选 · 查看订单')).toBeVisible();
    expect(screen.getByText('任选一项 · 编辑订单、取消订单')).toBeVisible();
    expect(screen.getByText('未满足')).toBeVisible();
    fireEvent.click(checkbox('查看订单'));
    expect(onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Orders', isGranted: true },
    ]);
    setChanges(new Map([['Orders', true]]));
    expect(screen.getByText('未满足')).toBeVisible();
    setChanges(
      new Map([
        ['Orders', true],
        ['Orders.Edit', true],
      ]),
    );
    expect(screen.getByText('未满足 → 已满足')).toBeVisible();
    expect(
      screen.getByLabelText(/订单页，已选 3 项，共 3 项，含本次改动/),
    ).toHaveAttribute('aria-current', 'true');
    expect(checkbox('取消订单')).toBeDisabled();
    expect(leaves()).toHaveLength(5);
  });

  it('批量选择本页主项，跳过其他页面引用、锁定项和仅单选操作', () => {
    const { onChange, setChanges } = renderBody(
      orderGroups,
      new Map(),
      [
        {
          ...menu('orders', '订单页', [
            'Orders',
            'Orders.Edit',
            'Orders.Details',
            'Orders.Export',
            'Orders.Cancel',
            'Settings.View',
          ]),
          visibility: {
            requiredPermissionName: 'Orders',
            anyPermissionNames: [],
            hasOtherConditions: true,
          },
        },
        menu('history', '历史订单', ['Orders.Export']),
      ],
      [
        ...ordinaryOrders,
        {
          name: 'Settings.View',
          section: '配置',
          description: '跨模块',
          individualOnly: true,
        },
      ],
    );
    expect(screen.queryByText('另有显示条件')).toBeNull();
    fireEvent.click(button('权限说明'));
    expect(screen.getByText('另有显示条件')).toBeVisible();
    const parent = checkbox('选择订单页下的权限');
    expect(parent).toBePartiallyChecked();
    fireEvent.click(parent);
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: true },
      { name: 'Orders.Edit', isGranted: true },
    ]);
    setChanges(
      new Map([
        ['Orders', true],
        ['Orders.Edit', true],
      ]),
    );
    expect(parent).toBeChecked();
    fireEvent.click(parent);
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: false },
      { name: 'Orders.Edit', isGranted: false },
      { name: 'Orders.Details', isGranted: false },
    ]);
  });

  it.each(['业务中心', '业务中心 › 订单页'])(
    '批量授予和撤销「%s」时保留已选和未选的高影响操作，均可单独更改',
    (path) => {
      const { onChange, setChanges } = renderBody(
        orderGroups,
        new Map(),
        [
          menu(
            'root',
            '业务中心',
            [],
            [
              menu('orders', '订单页', [
                'Orders',
                'Orders.Edit',
                'Orders.Details',
              ]),
            ],
          ),
        ],
        ordinaryOrders.map((usage) => ({
          ...usage,
          individualOnly: usage.name !== 'Orders',
        })),
      );
      expect(screen.getAllByText('仅单选')).toHaveLength(2);
      const branchToggle = checkbox(`选择${path}下的权限`);
      const edit = checkbox('编辑订单');
      const details = checkbox('查看订单明细');
      expect(edit).toHaveAccessibleDescription(/批量授予或撤销不会改变此项/);
      expect(branchToggle).not.toBePartiallyChecked();
      fireEvent.click(branchToggle);
      expect(onChange).toHaveBeenCalledExactlyOnceWith([
        { name: 'Orders', isGranted: true },
      ]);
      setChanges(new Map([['Orders', true]]));
      expect(branchToggle).toBeChecked();
      expect(edit).not.toBeChecked();
      expect(details).toBeChecked();
      fireEvent.click(branchToggle);
      expect(onChange).toHaveBeenLastCalledWith([
        { name: 'Orders', isGranted: false },
      ]);
      fireEvent.click(edit);
      expect(onChange).toHaveBeenLastCalledWith([
        { name: 'Orders.Edit', isGranted: true },
      ]);
      fireEvent.click(details);
      expect(onChange).toHaveBeenLastCalledWith([
        { name: 'Orders.Details', isGranted: false },
      ]);
    },
  );

  it('引用其他页面操作的菜单只展示条件，授权要到操作所属页面修改', () => {
    const view = renderBody(
      orderGroups,
      new Map(),
      [
        menu('orders', '订单页', ['Orders.Edit']),
        {
          ...menu('shortcut', '业务入口', []),
          visibility: {
            requiredPermissionName: 'Orders.Edit',
            anyPermissionNames: [],
            hasOtherConditions: false,
          },
        },
      ],
      [
        {
          name: 'Orders.Edit',
          section: '订单维护',
          description: '修改订单',
          individualOnly: true,
        },
      ],
      'shortcut',
    );
    expect(screen.getByRole('heading', { name: '业务入口' })).toBeVisible();
    expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
    fireEvent.click(button('查看编辑订单的授权位置'));
    expect(view.onChange).not.toHaveBeenCalled();
    expect(checkbox('编辑订单')).toHaveAccessibleDescription(/修改订单/);
    fireEvent.click(checkbox('编辑订单'));
    expect(view.onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Orders.Edit', isGranted: true },
    ]);
    view.setChanges(new Map([['Orders.Edit', true]]));
    expect(branch('业务入口').queryByRole('checkbox')).toBeNull();
    expect(checkbox('编辑订单')).toHaveFocus();
    expect(checkbox('编辑订单')).toBeChecked();
    fireEvent.click(button('权限说明'));
    expect(button('业务入口')).toHaveTextContent('未满足 → 已满足');
    fireEvent.click(screen.getByRole('radio', { name: '本次改动' }));
    expect(leaves()).toHaveLength(1);
    expect(screen.getByText('业务入口 · 未满足 → 已满足')).toBeVisible();
  });

  it('只用于显示的菜单可以检索、跳转，操作只在所属页面勾选', () => {
    const { onChange } = renderBody(orderGroups, new Map(), [
      menu('orders', '订单页', ['Orders']),
      {
        ...menu('shortcut', '快速下单', []),
        visibility: {
          requiredPermissionName: 'Orders',
          anyPermissionNames: [],
          hasOtherConditions: false,
        },
      },
    ]);
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '快速下单' },
    });
    expect(leaves()).toHaveLength(0);
    fireEvent.click(button('查看入口 · 快速下单'));
    expect(branch('快速下单').queryByRole('checkbox')).toBeNull();
    fireEvent.click(button('查看订单的授权位置'));
    expect(checkbox('查看订单')).toHaveFocus();
    expect(onChange).not.toHaveBeenCalled();
  });

  it('打开、关闭全部目录不联动，勾选子项提示缺少父权限而不自动补选', () => {
    const view = renderBody(orderGroups, new Map(), [
      menu('biz', '业务中心', [], [menu('orders', '订单页', ['Orders'])]),
    ]);
    fireEvent.click(button('全部收起'));
    expect(leaves()).toHaveLength(0);
    fireEvent.click(button('业务中心'));
    expect(leaves()).toHaveLength(0);
    fireEvent.click(button('全部展开'));
    expect(view.onChange).not.toHaveBeenCalled();
    fireEvent.click(checkbox('编辑订单'));
    expect(view.onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Orders.Edit', isGranted: true },
    ]);
    view.setChanges(new Map([['Orders.Edit', true]]));
    expect(checkbox('查看订单')).not.toBeChecked();
    expect(checkbox('编辑订单')).toHaveAccessibleDescription(
      /未选「查看订单」/,
    );
    fireEvent.click(button('全部收起'));
    fireEvent.click(screen.getByRole('radio', { name: '本次改动' }));
    expect(screen.queryByText('只看这些改动')).toBeNull();
    expect(leaves()).toEqual([checkbox('编辑订单')]);
  });

  it('默认显示本页按钮，说明按配置混排共用链接，跳转只定位不授权', () => {
    const { onChange } = renderBody(
      orderGroups,
      new Map(),
      [
        {
          ...menu('orders', '订单页', [
            'Orders.Edit',
            'Orders',
            'Orders.Details',
          ]),
          primaryPermissionNames: ['Orders'],
        },
        {
          ...menu('shortcut', '审核入口', ['Orders.Edit', 'Orders.Details']),
          primaryPermissionNames: ['Orders.Edit', 'Orders.Details'],
        },
      ],
      ordinaryOrders,
    );
    expect(
      branch('订单页').queryByRole('button', { name: /的授权位置/ }),
    ).toBeNull();
    expect(branch('订单页').getAllByRole('checkbox')).toEqual([
      checkbox('查看订单'),
    ]);
    fireEvent.click(button('权限说明'));
    const buttons = branch('订单页').getAllByRole('button', {
      name: /的授权位置/,
    });
    expect(buttons[0]).toHaveAccessibleName('查看编辑订单的授权位置');
    expect(buttons[1]).toHaveAccessibleName('查看订单明细的授权位置');
    const own = checkbox('查看订单');
    expect(
      buttons[0].compareDocumentPosition(own) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    expect(
      own.compareDocumentPosition(buttons[1]) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    expect(screen.getByRole('radio', { name: '菜单' })).toBeChecked();
    expect(screen.queryByText(/其他权限|独立功能|共用功能/)).toBeNull();
    fireEvent.click(screen.getByLabelText(/审核入口，已授权/));
    expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
    fireEvent.click(buttons[0]);
    expect(checkbox('编辑订单')).toHaveFocus();
    fireEvent.click(button('全部收起'));
    expect(leaves()).toHaveLength(0);
    fireEvent.click(screen.getByRole('radio', { name: '已授权' }));
    expect(checkbox('查看订单明细')).toBeChecked();
    expect(onChange).not.toHaveBeenCalled();
  });

  it.each([true, false])(
    '共用权限在主菜单编辑，不受排序和入口条件影响（重排 %s）',
    (reverse) => {
      const shortcut = {
        ...menu('a', '审核入口', ['Orders.Edit']),
        primaryPermissionNames: [],
        visibility: {
          requiredPermissionName: 'Orders.Edit',
          anyPermissionNames: [],
          hasOtherConditions: false,
        },
      };
      const owner = {
        ...menu('b', '订单页', ['Orders.Edit']),
        primaryPermissionNames: ['Orders.Edit'],
      };
      const { onChange } = renderBody(
        orderGroups,
        new Map(),
        reverse ? [owner, shortcut] : [shortcut, owner],
        ordinaryOrders,
      );
      expect(branch('审核入口').queryByRole('checkbox')).toBeNull();
      expect(branch('订单页').getAllByRole('checkbox')).toEqual([
        checkbox('编辑订单'),
      ]);
      expect(checkbox('编辑订单')).toHaveAccessibleDescription(
        /共用页面 · 审核入口/,
      );
      fireEvent.click(
        branch('审核入口').getByRole('button', {
          name: '查看编辑订单的授权位置',
        }),
      );
      expect(checkbox('编辑订单')).toHaveFocus();
      expect(onChange).not.toHaveBeenCalled();
    },
  );

  it('目标菜单不可定位时不误选第一项，允许继续手动选菜单', () => {
    renderBody(
      orderGroups,
      new Map(),
      [menu('orders', '订单页', ['Orders'])],
      undefined,
      'removed',
    );
    expect(screen.getByText(/此菜单没有可定位的权限/)).toBeVisible();
    expect(leaves()).toHaveLength(0);
    fireEvent.click(screen.getByLabelText(/订单页，已授权/));
    expect(checkbox('查看订单')).toBeEnabled();
  });

  it('按服务端的侧栏顺序显示权限，子权限跟随实际菜单绑定', () => {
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
    ).toEqual(['财务管理', '业务中心']);
    expect(nav.queryByText('快捷入口')).not.toBeInTheDocument();
    expect(nav.getByLabelText(/零售订单，已授权/)).toHaveAttribute(
      'aria-expanded',
      'true',
    );
    expect(
      screen.getByRole('heading', { name: '业务中心 › 销售业务 › 零售订单' }),
    ).toBeVisible();
    expect(checkbox('编辑订单')).toBeInTheDocument();
    expect(
      branch('业务中心 › 销售业务 › 零售订单').queryByRole('checkbox', {
        name: '查看订单明细',
      }),
    ).not.toBeInTheDocument();
    expect(
      branch('财务管理 › 财务分析').getByRole('checkbox', {
        name: '查看订单明细',
      }),
    ).toBeChecked();
    expect(screen.queryByText('系统设置')).toBeNull();
    fireEvent.click(screen.getByRole('radio', { name: '已授权' }));
    expect(screen.getByText('系统设置 · 未关联菜单')).toBeVisible();
    expect(checkbox('查看设置')).toBeChecked();
  });

  it('未关联菜单的操作有独立筛选入口，可搜索、撤销、核对改动，无空跳转', () => {
    const view = renderBody(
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
    expect(branch('订单页').getAllByRole('checkbox')).toHaveLength(1);
    fireEvent.click(screen.getByRole('radio', { name: '未关联菜单（5）' }));
    expect(leaves()).toHaveLength(5);
    expect(checkbox('编辑订单')).toHaveAccessibleDescription('更新订单信息');
    expect(
      screen.getByText('订单管理 › 订单维护接口 · 未关联菜单'),
    ).toBeVisible();
    expect(screen.queryByRole('button', { name: /订单维护接口/ })).toBeNull();
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '查看订单明细' },
    });
    expect(leaves()).toEqual([checkbox('查看订单明细')]);
    expect(checkbox('查看订单明细')).toBeChecked();
    fireEvent.click(checkbox('查看订单明细'));
    expect(view.onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Orders.Details', isGranted: false },
    ]);
    view.setChanges(new Map([['Orders.Details', false]]));
    fireEvent.click(screen.getByRole('radio', { name: '本次改动' }));
    expect(leaves()).toEqual([checkbox('查看订单明细')]);
    expect(checkbox('查看订单明细')).not.toBeChecked();
    fireEvent.click(button('返回权限树'));
    expect(leaves()).toEqual([checkbox('查看订单')]);
  });

  it('按钮全部移出后，引用其作为显示条件的入口仍可定位和撤销，跳转不授权', () => {
    const view = renderBody(
      orderGroups,
      new Map(),
      [
        {
          ...menu('shortcut', '业务入口', []),
          primaryPermissionNames: [],
          visibility: {
            requiredPermissionName: 'Settings.View',
            anyPermissionNames: [],
            hasOtherConditions: false,
          },
        },
      ],
      [],
    );
    expect(branch('业务入口').queryByRole('checkbox')).toBeNull();
    fireEvent.click(button('查看设置的授权位置'));
    expect(view.onChange).not.toHaveBeenCalled();
    expect(leaves()).toEqual([checkbox('查看设置')]);
    expect(checkbox('查看设置')).toBeChecked();
    fireEvent.click(checkbox('查看设置'));
    expect(view.onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Settings.View', isGranted: false },
    ]);
    fireEvent.click(button('返回权限树'));
    expect(branch('业务入口').queryByRole('checkbox')).toBeNull();
  });

  it('未关联筛选的说明可检索，已关联名称和单独入口不会吞掉本筛选结果', () => {
    renderBody(
      orderGroups,
      new Map(),
      [
        menu('settings', '设置', ['Settings.View']),
        {
          ...menu('entry', '查看设置', []),
          visibility: {
            requiredPermissionName: 'Settings.View',
            anyPermissionNames: [],
            hasOtherConditions: false,
          },
        },
      ],
      [
        {
          name: 'Orders.Edit',
          section: '接口',
          description: '查看设置后修改订单',
          individualOnly: true,
        },
      ],
    );
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '查看设置' },
    });
    expect(leaves()).toEqual([checkbox('查看设置')]);
    fireEvent.click(button('权限说明'));
    fireEvent.click(screen.getByRole('radio', { name: '未关联菜单（5）' }));
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '查看设置' },
    });
    expect(leaves()).toEqual([checkbox('编辑订单')]);
  });

  it('移出最后一项后保留搜索、已授权和逐项撤销，不尝试跳转空菜单', () => {
    const groups = [
      {
        name: 'Settings',
        displayName: '设置',
        permissions: [
          { name: 'Settings.View', displayName: '查看设置', isGranted: true },
        ],
      },
    ];
    const { onChange, setChanges } = renderBody(
      groups,
      new Map(),
      [{ ...menu('empty', '已移空', []), primaryPermissionNames: [] }],
      [],
    );
    expect(checkbox('查看设置')).toBeChecked();
    expect(screen.queryByRole('button', { name: '已移空' })).toBeNull();
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: 'Settings.View' },
    });
    fireEvent.click(screen.getByRole('radio', { name: '已授权' }));
    fireEvent.click(checkbox('查看设置'));
    expect(onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Settings.View', isGranted: false },
    ]);
    setChanges(new Map([['Settings.View', false]]));
    expect(checkbox('查看设置')).not.toBeChecked();
    fireEvent.click(screen.getByRole('radio', { name: '本次改动' }));
    expect(screen.getByText('撤销')).toBeVisible();
    expect(screen.getByText('设置 · 未关联菜单')).toBeVisible();
  });

  it('单点修改不追加同组动作，搜索状态不出现分支开关', () => {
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
      [ordinaryOrders[0], ...usages],
    );
    expect(
      screen.queryByRole('button', { name: /全选操作|清空操作/ }),
    ).toBeNull();
    fireEvent.click(checkbox('查看订单'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: true },
    ]);
    expect(checkbox('编辑订单')).toHaveAccessibleDescription(
      /影响当前订单审批/,
    );
    fireEvent.click(checkbox('查看订单明细'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders.Details', isGranted: false },
    ]);
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '影响当前订单审批' },
    });
    expect(leaves()).toHaveLength(2);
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
          { name: 'Ordering.View', displayName: '查看订单', isGranted: true },
        ],
      },
      {
        name: 'Shipping',
        displayName: '物流',
        permissions: [
          { name: 'Shipping.Manage', displayName: '管理配送', isGranted: true },
          { name: 'Shipping.View', displayName: '查看配送', isGranted: true },
        ],
      },
    ];
    const usages = groups.flatMap(({ permissions }) =>
      permissions.map((permission) => ({
        name: permission.name,
        section: '管理接口',
        description: '',
        individualOnly: false,
      })),
    );
    const { onChange } = renderBody(
      groups,
      new Map(),
      [
        menu('orders', '订单', ['Ordering.Manage', 'Ordering.View']),
        menu('shipping', '物流', ['Shipping.Manage', 'Shipping.View']),
      ],
      usages,
    );
    expect(screen.getByRole('heading', { name: '订单' })).toBeVisible();
    expect(
      branch('订单').queryByRole('checkbox', { name: '管理配送' }),
    ).toBeNull();
    fireEvent.click(checkbox('选择订单下的权限'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Ordering.Manage', isGranted: true },
    ]);
    expect(checkbox('管理配送')).toBeChecked();
    expect(checkbox('选择物流下的权限')).toBeChecked();
    fireEvent.click(checkbox('选择物流下的权限'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Shipping.Manage', isGranted: false },
      { name: 'Shipping.View', isGranted: false },
    ]);
  });

  it('报表页只编辑独立查询权限，配置和审核仅作入口说明，导出操作只在导出页出现', () => {
    const labels = {
      'Reports.Read': '报表查询（只读）',
      'Reports.Configuration': '报表配置',
      'Reports.Review': '报表审核',
      'Reports.Review.Export': '报表审核·导出',
    };
    const permissions = Object.entries(labels).map(([name, displayName]) => ({
      name,
      displayName,
      isGranted: false,
      parentName: name.endsWith('.Export') ? 'Reports.Review' : undefined,
    }));
    const view = renderBody(
      [{ name: 'Reports', displayName: '报表', permissions }],
      new Map(),
      [
        {
          ...menu('reports', '报表查询', ['Reports.Read']),
          visibility: {
            requiredPermissionName: null,
            anyPermissionNames: [
              'Reports.Read',
              'Reports.Review',
              'Reports.Configuration',
            ],
            hasOtherConditions: false,
          },
        },
        menu('export', '导出管理', ['Reports.Review.Export']),
        menu('config', '配置管理', ['Reports.Configuration']),
      ],
      permissions.map(({ name }) => ({
        name,
        section: '审核',
        description:
          name === 'Reports.Configuration' ? '员工报表查询不需要该权限' : '',
        individualOnly: true,
      })),
      'reports',
    );
    expect(leaves()).toHaveLength(1);
    expect(screen.queryByText('报表审核·导出')).toBeNull();
    expect(screen.queryByText(/同时关联/)).toBeNull();
    fireEvent.click(checkbox('报表查询（只读）'));
    expect(view.onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Reports.Read', isGranted: true },
    ]);
    view.setChanges(new Map([['Reports.Read', true]]));
    expect(screen.queryByText(/将授予|撤回|未满足|已满足/)).toBeNull();
    expect(
      screen.queryByRole('button', { name: '查看报表配置的授权位置' }),
    ).toBeNull();
    fireEvent.click(button('权限说明'));
    expect(screen.getByText('未满足 → 已满足')).toBeVisible();
    fireEvent.click(button('查看报表配置的授权位置'));
    expect(checkbox('报表配置')).not.toBeChecked();
    expect(branch('报表查询').getAllByRole('checkbox')).toHaveLength(1);
    fireEvent.click(screen.getByLabelText(/导出管理，已授权/));
    expect(checkbox('报表审核·导出')).not.toBeChecked();
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: '报表查询' },
    });
    expect(leaves()).toEqual([checkbox('报表查询（只读）')]);
    fireEvent.click(screen.getByRole('radio', { name: '已授权' }));
    expect(leaves()).toHaveLength(0);
  });

  it.each([true, false])(
    '旧服务共享入口按固定主菜单归属，未声明的子操作不跟随（重排 %s）',
    (reverse) => {
      const menus = [
        menu('a', '营业订单', ['Orders']),
        menu('b', '订单查询入口', ['Orders']),
      ];
      renderBody(orderGroups, new Map(), reverse ? menus.reverse() : menus);
      expect(branch('营业订单').getAllByRole('checkbox')).toEqual([
        checkbox('查看订单'),
      ]);
      expect(branch('订单查询入口').queryByRole('checkbox')).toBeNull();
      expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
      fireEvent.change(screen.getByRole('searchbox'), {
        target: { value: '编辑订单' },
      });
      expect(checkbox('编辑订单')).toBeEnabled();
      expect(screen.getByText('订单管理 · 未关联菜单')).toBeVisible();
    },
  );

  it('两个菜单明确共用同一操作时，草稿视图和全局检索按权限去重', () => {
    const view = renderBody(orderGroups, new Map(), [
      menu('a', '营业订单', ['Orders', 'Orders.Edit']),
      menu('b', '订单查询入口', ['Orders', 'Orders.Edit']),
    ]);
    fireEvent.click(checkbox('编辑订单'));
    expect(view.onChange).toHaveBeenLastCalledWith([
      { name: 'Orders.Edit', isGranted: true },
    ]);
    view.setChanges(new Map([['Orders.Edit', true]]));
    fireEvent.click(
      branch('订单查询入口').getByRole('button', {
        name: '查看编辑订单的授权位置',
      }),
    );
    expect(checkbox('编辑订单')).toBeChecked();
    expect(screen.getAllByRole('checkbox', { name: '编辑订单' })).toHaveLength(
      1,
    );
    expect(screen.queryByText(/同时关联/)).toBeNull();
    expect(
      screen.getAllByRole('button', { name: '共用页面 · 订单查询入口' }),
    ).toHaveLength(2);
    expect(
      screen.queryByText(/共用页面 ·/, { selector: 'span:not([hidden])' }),
    ).toBeNull();
    fireEvent.click(button('权限说明'));
    expect(
      screen.getAllByText('共用页面 · 订单查询入口', {
        selector: 'span:not([hidden])',
      }),
    ).toHaveLength(2);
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
  it.each([true, false])(
    '无菜单回退仅允许逐项编辑，普通权限也不能批量提交（同一业务 %s）',
    (sameSection) => {
      const usages = ordinaryOrders.map((row) =>
        sameSection ? row : { ...row, section: row.name },
      );
      const { onChange } = renderBody(orderGroups, new Map(), [], usages);
      expect(
        screen.queryByRole('button', { name: /全选操作|清空操作/ }),
      ).toBeNull();
      fireEvent.click(checkbox('查看订单'));
      expect(onChange).toHaveBeenCalledExactlyOnceWith([
        { name: 'Orders', isGranted: true },
      ]);
      fireEvent.click(checkbox('查看订单明细'));
      expect(onChange).toHaveBeenLastCalledWith([
        { name: 'Orders.Details', isGranted: false },
      ]);
      fireEvent.click(button('折叠查看订单子权限'));
      expect(
        screen.queryByRole('button', { name: /全选操作|清空操作/ }),
      ).toBeNull();
    },
  );

  it('批量操作只提交本组可编辑且状态变化的权限', () => {
    const { onChange, setChanges } = renderBody(
      orderGroups,
      new Map([
        ['Orders.Edit', true],
        ['Settings.View', false],
      ]),
      [
        menu(
          'orders',
          '订单页',
          ordinaryOrders.map(({ name }) => name),
        ),
      ],
      ordinaryOrders,
    );

    fireEvent.click(checkbox('选择订单页下的权限'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: true },
    ]);

    setChanges(
      new Map([
        ['Orders.Edit', true],
        ['Orders', true],
      ]),
    );
    fireEvent.click(checkbox('选择订单页下的权限'));
    expect(onChange).toHaveBeenLastCalledWith([
      { name: 'Orders', isGranted: false },
      { name: 'Orders.Edit', isGranted: false },
      { name: 'Orders.Details', isGranted: false },
    ]);
    expect(checkbox('导出订单')).toBeChecked();
    expect(checkbox('取消订单')).not.toBeChecked();
    fireEvent.click(button('全部收起'));
    expect(
      screen.queryByRole('button', { name: /全选操作|清空操作/ }),
    ).toBeNull();
  });

  it('权限展开和折叠只改变可见项', () => {
    const { onChange } = renderBody();
    expect(checkbox('编辑订单')).toBeInTheDocument();
    expect(
      screen.queryByRole('button', { name: /全选操作|清空操作/ }),
    ).toBeNull();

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
    const { onChange } = renderBody(
      orderGroups,
      new Map([
        ['Orders', true],
        ['Orders.Details', false],
      ]),
    );

    fireEvent.click(screen.getByRole('radio', { name: '已授权' }));
    expect(screen.queryByRole('checkbox', { name: '查看订单' })).toBeNull();
    expect(checkbox('查看订单明细')).not.toBeChecked();
    expect(screen.queryByText('将取消')).toBeNull();
    fireEvent.click(checkbox('查看订单明细'));
    expect(onChange).toHaveBeenCalledExactlyOnceWith([
      { name: 'Orders.Details', isGranted: true },
    ]);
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
    expect(screen.getByRole('alert')).toHaveTextContent('红字凭证');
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
