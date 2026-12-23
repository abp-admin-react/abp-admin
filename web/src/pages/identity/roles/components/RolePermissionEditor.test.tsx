import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { IdentityRoleDto } from '@/abp/identity';
import type { PermissionGroup, PermissionListResult } from '@/abp/permissions';
import { RequestSessionContextChangedError } from '@/requestErrorConfig';
import RolePermissionEditor from './RolePermissionEditor';

const api = vi.hoisted(() => ({
  getRolePermissions: vi.fn(),
  updateRolePermissions: vi.fn(),
  block: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  history: { block: api.block },
  useIntl: () => ({
    formatMessage: ({ defaultMessage }: { defaultMessage: string }) =>
      defaultMessage,
  }),
}));
vi.mock('@/abp/permissions', () => ({
  getRolePermissions: api.getRolePermissions,
  updateRolePermissions: api.updateRolePermissions,
}));

const role: IdentityRoleDto = { id: 'role-1', name: '订单专员' };
const requestContext = { userId: 'operator-1', tenantId: undefined };

const groups: PermissionGroup[] = [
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
        name: 'Orders.Delete',
        displayName: '删除订单',
        parentName: 'Orders',
        isGranted: false,
      },
      {
        name: 'Orders.Export',
        displayName: '导出订单',
        parentName: 'Orders',
        isGranted: true,
        isEditable: false,
      },
      {
        name: 'Orders.Refund',
        displayName: '退款',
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

const ordersEdit = { name: 'Orders.Edit', isGranted: true };
const settingsView = { name: 'Settings.View', isGranted: false };
const renamed = {
  response: {
    status: 409,
    data: { error: { code: 'AbpAdmin:RolePermissionTargetChanged' } },
  },
};

function snapshot(
  changes: { name: string; isGranted: boolean }[] = [],
): PermissionListResult {
  return {
    entityDisplayName: role.name,
    groups: groups.map((group) => ({
      ...group,
      permissions: group.permissions.map((permission) => ({
        ...permission,
        isGranted:
          changes.find((change) => change.name === permission.name)
            ?.isGranted ?? permission.isGranted,
      })),
    })),
  };
}

const orderMenu = {
  id: 'orders',
  path: '/orders',
  title: '订单页',
  isCustomTitle: true,
  templateKey: null,
  name: null,
  icon: null,
  children: [],
  permissionNames: ['Orders.Edit', 'Orders.Export', 'Orders', 'Orders.Delete'],
  visibility: {
    requiredPermissionName: 'Orders',
    anyPermissionNames: [],
    hasOtherConditions: false,
  },
};

function renderEditor(
  fromMenu = false,
  initialPermissionName?: string,
  target = role,
  tenantId?: string,
) {
  const onClose = vi.fn();
  const onRefreshSession = vi.fn();
  const onStaleRole = vi.fn();
  const tree = (open: boolean) => (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        {open && (
          <RolePermissionEditor
            role={target}
            initialMenuId={fromMenu ? 'orders' : undefined}
            initialMenuPath={fromMenu ? '/orders' : undefined}
            initialPermissionName={initialPermissionName}
            userId={requestContext.userId}
            tenantId={tenantId}
            tenantName={tenantId ? '华东' : undefined}
            onClose={onClose}
            onRefreshSession={onRefreshSession}
            onStaleRole={onStaleRole}
          />
        )}
      </App>
    </ConfigProvider>
  );
  const { rerender } = render(tree(true));
  return {
    onClose,
    onRefreshSession,
    onStaleRole,
    removeEditor: () => rerender(tree(false)),
  };
}

const permission = (name: string) => screen.getByRole('checkbox', { name });
const saveButton = () => screen.getByRole('button', { name: '保存变更' });

describe('角色功能权限编辑', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    api.getRolePermissions.mockResolvedValue(snapshot());
    api.updateRolePermissions.mockResolvedValue(undefined);
  });

  it('内置管理员可展开查看实际未授权项，半选框保持只读', async () => {
    api.getRolePermissions.mockResolvedValue({
      entityDisplayName: 'admin',
      groups: [
        {
          name: 'Ledger',
          displayName: '账簿',
          permissions: [
            {
              name: 'Ledger.View',
              displayName: '查看调账',
              isGranted: true,
              isEditable: false,
            },
            {
              name: 'Ledger.Self',
              displayName: '可审批自己提交的调账单',
              isGranted: false,
              isEditable: false,
            },
          ],
        },
      ],
      menuTree: [
        {
          ...orderMenu,
          title: '调账',
          permissionNames: ['Ledger.View', 'Ledger.Self'],
        },
      ],
    });
    renderEditor(false, undefined, { ...role, name: 'admin' });
    const group = await screen.findByRole('checkbox', {
      name: '选择调账下的权限',
    });
    expect(group).toBeDisabled();
    await waitFor(() => expect(group).toBePartiallyChecked());
    const details = screen.getByText(/未授权（1）/);
    expect(details).not.toBeVisible();
    fireEvent.click(screen.getByText(/内置管理员的权限由系统维护/));
    expect(details).toBeVisible();
    expect(details).toHaveTextContent('可审批自己提交的调账单');
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
  });

  it.each([
    {
      name: 'admin',
      tenantId: undefined,
      label: '平台超级管理员',
      scope: '宿主端',
      isEditable: false,
    },
    {
      name: 'ADMIN',
      tenantId: 'tenant-1',
      label: '租户管理员',
      scope: '当前租户',
      isEditable: true,
    },
  ])(
    '$label 只读且可搜索，旧服务返回可编辑也不会开放写入',
    async ({ name, label, scope, tenantId, isEditable }) => {
      const permissions = [
        {
          name: 'AbpIdentity.Roles',
          displayName: '查看角色',
          isGranted: true,
          isEditable,
        },
        {
          name: 'AbpIdentity.Roles.ManagePermissions',
          displayName: '管理角色权限',
          isGranted: true,
          isEditable,
        },
      ];
      api.getRolePermissions.mockResolvedValue({
        entityDisplayName: name,
        groups: [{ name: 'Identity', displayName: '身份管理', permissions }],
        menuTree: [
          {
            ...orderMenu,
            title: '角色',
            permissionNames: permissions.map((p) => p.name),
          },
        ],
      });
      renderEditor(false, undefined, { ...role, name }, tenantId);
      const viewRoles = await screen.findByRole('checkbox', {
        name: '查看角色',
      });
      await waitFor(() => expect(screen.getByText(label)).toBeVisible());
      expect(screen.getByRole('alert')).toHaveTextContent('仅供查看');
      expect(screen.getByRole('alert')).toHaveTextContent(
        `${scope}的全部常规权限`,
      );
      expect(screen.getByRole('alert')).toHaveTextContent(
        '业务审批规则仍然生效',
      );
      expect(screen.getByRole('alert')).toHaveTextContent(
        '自批等敏感操作需单独授权',
      );
      expect(viewRoles).toBeChecked();
      expect(viewRoles).toBeDisabled();
      const branch = screen.getByRole('checkbox', { name: '选择角色下的权限' });
      expect(branch).toBeDisabled();
      expect(branch).toBeChecked();
      fireEvent.click(branch);
      expect(viewRoles).toBeChecked();
      expect(screen.queryByRole('radio', { name: '本次改动' })).toBeNull();
      fireEvent.change(screen.getByRole('searchbox'), {
        target: { value: '管理角色权限' },
      });
      expect(screen.queryByRole('checkbox', { name: '查看角色' })).toBeNull();
      expect(permission('管理角色权限')).toBeDisabled();
      fireEvent.click(permission('管理角色权限'));
      expect(permission('管理角色权限')).toBeChecked();
      expect(screen.queryByRole('button', { name: '保存变更' })).toBeNull();
      expect(api.updateRolePermissions).not.toHaveBeenCalled();
    },
  );

  it('从菜单跳转后指向发生变化时不能编辑', async () => {
    api.getRolePermissions.mockResolvedValueOnce({
      ...snapshot(),
      menuTree: [],
    });
    renderEditor(true);
    await waitFor(() => {
      expect(screen.getByText(/菜单指向已变化/)).toBeVisible();
    });
    expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
  });

  it('按菜单按钮顺序展示，跳转仅定位，不勾选或补授父权限', async () => {
    api.getRolePermissions.mockResolvedValue({
      ...snapshot(),
      permissionUsages: [],
      menuTree: [
        {
          ...orderMenu,
          id: 'biz',
          title: '业务中心',
          path: '/biz',
          visibility: undefined,
          permissionNames: [],
          children: [orderMenu],
        },
      ],
    });
    renderEditor(true, 'Orders.Edit');
    const target = await screen.findByRole('checkbox', { name: '编辑订单' });
    expect(target).toHaveFocus();
    expect(target).not.toBeChecked();
    expect(saveButton()).toBeDisabled();
    expect(
      screen
        .getAllByRole('checkbox')
        .map((el) => el.getAttribute('name'))
        .filter(Boolean),
    ).toEqual(orderMenu.permissionNames);
    fireEvent.click(target);
    expect(permission('查看订单')).not.toBeChecked();
    expect(permission('删除订单')).not.toBeChecked();
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
  });

  it('从共用按钮跳入时，直接聚焦唯一授权位置，不把同一按钮复制到页面', async () => {
    api.getRolePermissions.mockResolvedValueOnce({
      ...snapshot(),
      permissionUsages: [],
      menuTree: [
        {
          ...orderMenu,
          primaryPermissionNames: orderMenu.permissionNames.filter(
            (name) => name !== 'Orders.Edit',
          ),
        },
        {
          ...orderMenu,
          id: 'fast',
          primaryPermissionNames: ['Orders.Edit'],
          path: '/fast',
          title: '快捷下单',
          permissionNames: ['Orders.Edit'],
        },
      ],
    });
    renderEditor(true, 'Orders.Edit');
    const target = await screen.findByRole('checkbox', { name: '编辑订单' });
    expect(target).toHaveFocus();
    expect(target).not.toBeChecked();
    expect(
      screen.getAllByRole('checkbox').filter((el) => el.hasAttribute('name')),
    ).toEqual([target]);
    expect(saveButton()).toBeDisabled();
  });

  const directorySnapshot = (
    directory: string,
    changes: { name: string; isGranted: boolean }[] = [],
  ) => ({
    ...snapshot(changes),
    permissionUsages: [],
    menuTree: [
      {
        ...orderMenu,
        id: directory,
        title: '业务中心',
        path: '/biz',
        visibility: undefined,
        permissionNames: [],
        children: [orderMenu],
      },
    ],
  });

  it('目录全选后可逐项排除，跳过锁定项与其他目录，只提交仍需写入的差量', async () => {
    const deleted = { name: 'Orders.Delete', isGranted: true };
    api.getRolePermissions
      .mockResolvedValueOnce(directorySnapshot('biz'))
      .mockResolvedValueOnce(directorySnapshot('biz', [deleted]))
      .mockResolvedValueOnce(directorySnapshot('biz', [deleted, ordersEdit]));
    const { onClose } = renderEditor(true, 'Orders.Edit');
    const branch = await screen.findByRole('checkbox', {
      name: '选择业务中心下的权限',
    });
    fireEvent.click(branch);
    expect(branch).toBeChecked();
    expect(permission('编辑订单')).toBeChecked();
    expect(permission('删除订单')).toBeChecked();
    fireEvent.click(permission('查看订单'));
    expect(branch).toBePartiallyChecked();
    fireEvent.click(saveButton());
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.updateRolePermissions).toHaveBeenCalledExactlyOnceWith(
      role,
      [ordersEdit],
      requestContext,
      [{ name: 'Orders.Edit', isGranted: false }],
      undefined,
    );
  });

  it('目录批选后页面移到不同的同名目录时中止保存', async () => {
    api.getRolePermissions
      .mockResolvedValueOnce(directorySnapshot('first'))
      .mockResolvedValueOnce(directorySnapshot('second'));
    renderEditor(true, 'Orders.Edit');
    fireEvent.click(
      await screen.findByRole('checkbox', { name: '选择业务中心下的权限' }),
    );
    fireEvent.click(saveButton());
    await screen.findByText(/菜单配置已变化/);
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
  });

  it('目录批选后有操作改为仅单选时，旧草稿不能绕过逐项确认', async () => {
    api.getRolePermissions
      .mockResolvedValueOnce(directorySnapshot('biz'))
      .mockResolvedValueOnce({
        ...directorySnapshot('biz'),
        permissionUsages: [
          {
            name: 'Orders.Delete',
            section: '订单',
            description: '删除订单',
            individualOnly: true,
          },
        ],
      });
    renderEditor();
    fireEvent.click(
      await screen.findByRole('checkbox', { name: '选择业务中心下的权限' }),
    );
    fireEvent.click(saveButton());
    expect(await screen.findByText(/部分操作现需单独勾选/)).toBeVisible();
    expect(saveButton()).toBeDisabled();
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
  });

  it('按钮仍在原页但主页面被修改时，保存前回读会拦截旧草稿', async () => {
    const view = (primary: boolean) => ({
      ...snapshot(),
      permissionUsages: [],
      menuTree: [
        {
          ...orderMenu,
          primaryPermissionNames: orderMenu.permissionNames.filter(
            (name) => primary || name !== 'Orders.Edit',
          ),
        },
        {
          ...orderMenu,
          id: 'fast',
          path: '/fast',
          title: '快捷下单',
          permissionNames: ['Orders.Edit'],
          primaryPermissionNames: primary ? [] : ['Orders.Edit'],
        },
      ],
    });
    api.getRolePermissions
      .mockResolvedValueOnce(view(true))
      .mockResolvedValueOnce(view(false));
    renderEditor(true, 'Orders.Edit');
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    fireEvent.click(saveButton());
    await screen.findByText(/菜单配置已变化/);
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
  });

  it('打开后按钮被移出本页则停止提交，仅调整顺序时仍只保存勾选的一项', async () => {
    const view = (permissionNames: string[]) => ({
      ...snapshot(),
      permissionUsages: [],
      menuTree: [{ ...orderMenu, permissionNames }],
    });
    api.getRolePermissions
      .mockResolvedValueOnce(view(orderMenu.permissionNames))
      .mockResolvedValueOnce(view(['Orders']));
    const { removeEditor } = renderEditor(true, 'Orders.Edit');
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    fireEvent.click(saveButton());
    await screen.findByText(/菜单配置已变化/);
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
    removeEditor();

    const reversed = [...orderMenu.permissionNames].reverse();
    api.getRolePermissions
      .mockResolvedValueOnce(view(orderMenu.permissionNames))
      .mockResolvedValueOnce(view(reversed))
      .mockResolvedValueOnce({ ...view(reversed), ...snapshot([ordersEdit]) });
    const { onClose } = renderEditor(true, 'Orders.Edit');
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    fireEvent.click(saveButton());
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.updateRolePermissions).toHaveBeenCalledTimes(1);
    expect(api.updateRolePermissions.mock.calls[0][1]).toEqual([ordersEdit]);
  });

  it('定位到锁定的按钮时显示目标并保留锁定状态，不聚焦相邻的可编辑权限', async () => {
    api.getRolePermissions.mockResolvedValueOnce({
      ...snapshot(),
      permissionUsages: [],
      menuTree: [orderMenu],
    });
    renderEditor(true, 'Orders.Export');
    const target = await screen.findByRole('checkbox', { name: '导出订单' });
    expect(target).toBeDisabled();
    expect(target).toBeChecked();
    expect(target.closest('[data-target="true"]')).toHaveFocus();
    expect(saveButton()).toBeDisabled();
  });

  it.each([
    ['页面被隐藏', { menuTree: [] }],
    ['旧版服务缺少菜单', {}],
    [
      '按钮已改到其他页面',
      {
        menuTree: [
          { ...orderMenu, permissionNames: ['Orders'] },
          { ...orderMenu, id: 'elsewhere', path: '/other' },
        ],
      },
    ],
    [
      '按钮仅保留为显示条件',
      {
        menuTree: [
          {
            ...orderMenu,
            permissionNames: [],
            visibility: {
              ...orderMenu.visibility,
              requiredPermissionName: 'Orders.Edit',
            },
          },
        ],
      },
    ],
    ['权限不可用', { menuTree: [orderMenu], groups: [groups[1]] }],
  ])('%s时不定位到无关联权限', async (_, response) => {
    api.getRolePermissions.mockResolvedValueOnce({
      ...snapshot(),
      ...response,
    });
    renderEditor(true, 'Orders.Edit');
    await waitFor(() =>
      expect(screen.getByText(/所选按钮已变更或不可用/)).toBeVisible(),
    );
    expect(screen.queryByRole('checkbox')).toBeNull();
    expect(saveButton()).toBeDisabled();
  });

  it('移出菜单的已授权按钮不按父权限挂回，仍可从搜索找到并撤销', async () => {
    api.getRolePermissions.mockResolvedValue({
      ...snapshot([ordersEdit]),
      permissionUsages: [],
      menuTree: [{ ...orderMenu, permissionNames: ['Orders'] }],
    });
    renderEditor(true);
    expect(
      await screen.findByRole('checkbox', { name: '查看订单' }),
    ).toBeEnabled();
    expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
    fireEvent.change(screen.getByRole('searchbox'), {
      target: { value: 'Orders.Edit' },
    });
    expect(permission('编辑订单')).toBeChecked();
    fireEvent.click(permission('编辑订单'));
    fireEvent.click(saveButton());
    await waitFor(() =>
      expect(api.updateRolePermissions).toHaveBeenCalledTimes(1),
    );
    expect(api.updateRolePermissions.mock.calls[0][1]).toEqual([
      { name: 'Orders.Edit', isGranted: false },
    ]);
  });

  it('注册默认角色状态变化时阻止提交', async () => {
    api.getRolePermissions
      .mockResolvedValueOnce({ ...snapshot(), isDefault: false })
      .mockResolvedValueOnce({ ...snapshot(), isDefault: true });
    renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    fireEvent.click(saveButton());
    expect(await screen.findByText(/旧版默认角色标记/)).toBeVisible();
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
  });

  it('精确勾选保留父项、其他子项和锁定项，搜索隐藏的草稿只按差量提交', async () => {
    api.updateRolePermissions.mockImplementationOnce(async () => {
      api.getRolePermissions.mockResolvedValue(
        snapshot([ordersEdit, settingsView]),
      );
    });
    const { onClose, onRefreshSession } = renderEditor();
    const edit = await screen.findByRole('checkbox', { name: '编辑订单' });
    expect(saveButton()).toBeDisabled();

    fireEvent.click(edit);
    expect(edit).toBeChecked();
    expect(permission('查看订单')).not.toBeChecked();
    expect(permission('删除订单')).not.toBeChecked();
    expect(permission('导出订单')).toBeChecked();
    expect(permission('导出订单')).toBeDisabled();
    expect(permission('退款')).not.toBeChecked();
    expect(permission('退款')).toBeDisabled();

    fireEvent.change(screen.getByLabelText('搜索权限'), {
      target: { value: '查看设置' },
    });
    const settings = await screen.findByRole('checkbox', { name: '查看设置' });
    expect(screen.queryByRole('checkbox', { name: '编辑订单' })).toBeNull();
    expect(settings).toBeChecked();
    fireEvent.click(settings);
    expect(settings).not.toBeChecked();
    expect(screen.getByText('新增 1 项，撤销 1 项')).toBeInTheDocument();

    fireEvent.click(saveButton());
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(onRefreshSession).toHaveBeenCalledTimes(1);
    expect(api.updateRolePermissions).toHaveBeenCalledTimes(1);
    expect(api.updateRolePermissions).toHaveBeenCalledWith(
      role,
      [ordersEdit, settingsView],
      requestContext,
      [
        { name: 'Orders.Edit', isGranted: false },
        { name: 'Settings.View', isGranted: true },
      ],
      undefined,
    );
    expect(api.getRolePermissions.mock.lastCall).toEqual([
      role,
      requestContext,
    ]);
    expect(
      api.getRolePermissions.mock.invocationCallOrder.at(-1),
    ).toBeGreaterThan(api.updateRolePermissions.mock.invocationCallOrder[0]);
  });

  it('保存前操作变成菜单显示条件时直接报错提示刷新，不写入或自动重试', async () => {
    const menus = (requiredPermissionName: string) => ({
      ...snapshot(),
      menuTree: [
        {
          id: 'orders',
          title: '订单页',
          path: '/orders',
          isCustomTitle: true,
          permissionNames: ['Orders', 'Orders.Edit'],
          visibility: {
            requiredPermissionName,
            anyPermissionNames: [],
            hasOtherConditions: false,
          },
          children: [],
        },
      ],
    });
    api.getRolePermissions
      .mockResolvedValueOnce(menus('Orders'))
      .mockResolvedValue(menus('Orders.Edit'));
    renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    fireEvent.click(saveButton());
    await waitFor(() =>
      expect(
        screen.getByText('保存失败，菜单配置已变化，请刷新页面后重试。'),
      ).toBeVisible(),
    );
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
    expect(saveButton()).toBeDisabled();
    expect(api.getRolePermissions).toHaveBeenCalledTimes(2);
  });

  it('角色改名后阻止使用首次打开时的名称写入', async () => {
    const { onRefreshSession } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    api.getRolePermissions.mockRejectedValueOnce(renamed);

    fireEvent.click(saveButton());
    expect(await screen.findByText(/角色名称已变更/)).toBeInTheDocument();
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
    expect(onRefreshSession).not.toHaveBeenCalled();
  });

  it('另一管理员在权限读取后改名时，PUT 拒绝后禁止继续保存并刷新列表', async () => {
    const { onRefreshSession, onStaleRole } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    api.updateRolePermissions.mockRejectedValueOnce(renamed);
    fireEvent.click(saveButton());
    expect(await screen.findByText(/角色名称已变更/)).toBeInTheDocument();
    expect(saveButton()).toBeDisabled();
    expect(api.updateRolePermissions).toHaveBeenCalledExactlyOnceWith(
      role,
      [ordersEdit],
      requestContext,
      [{ name: 'Orders.Edit', isGranted: false }],
      undefined,
    );
    expect(onStaleRole).toHaveBeenCalledOnce();
    expect(onRefreshSession).not.toHaveBeenCalled();
  });

  it('冲突后重新核对不能把旧草稿带入新的注册默认角色', async () => {
    api.getRolePermissions.mockResolvedValue({
      ...snapshot(),
      isDefault: false,
    });
    renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    api.updateRolePermissions.mockRejectedValueOnce({
      response: { status: 409, data: { error: { code: 'Client:Conflict' } } },
    });
    fireEvent.click(saveButton());
    expect(await screen.findByText(/授权状态已变化/)).toBeVisible();
    api.getRolePermissions.mockResolvedValueOnce({
      ...snapshot(),
      isDefault: true,
    });
    fireEvent.click(screen.getByRole('button', { name: '重新核对' }));
    expect(await screen.findByText(/旧版默认角色标记已变化/)).toBeVisible();
    expect(permission('编辑订单')).toBeDisabled();
    expect(api.updateRolePermissions).toHaveBeenCalledOnce();
  });

  it('预读后授权发生冲突时保留草稿，核对前不重发写入', async () => {
    const { onClose } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    api.updateRolePermissions.mockRejectedValueOnce({
      response: { status: 409, data: { error: { code: 'Client:Conflict' } } },
    });
    fireEvent.click(saveButton());
    expect(await screen.findByText(/授权状态已变化/)).toBeVisible();
    expect(permission('编辑订单')).toBeChecked();
    expect(permission('编辑订单')).toBeDisabled();
    expect(screen.queryByRole('button', { name: '保存变更' })).toBeNull();
    api.getRolePermissions.mockResolvedValueOnce(snapshot([ordersEdit]));
    fireEvent.click(screen.getByRole('button', { name: '重新核对' }));
    await waitFor(() => expect(onClose).toHaveBeenCalledOnce());
    expect(api.updateRolePermissions).toHaveBeenCalledOnce();
  });

  it('提交成功后才改名时保留回执，避免误导操作者再次写入', async () => {
    const { onRefreshSession } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    api.updateRolePermissions.mockImplementationOnce(async () => {
      api.getRolePermissions.mockRejectedValueOnce(renamed);
    });
    fireEvent.click(saveButton());
    expect(
      await screen.findByText(/已提交，无法核对。角色名称已变更/),
    ).toBeInTheDocument();
    expect(saveButton()).toBeDisabled();
    expect(api.updateRolePermissions).toHaveBeenCalledOnce();
    expect(onRefreshSession).toHaveBeenCalledOnce();
  });

  it.each([
    [{ response: { status: 404 } }, /角色已删除或不可见/],
    [
      {
        response: {
          status: 409,
          data: { error: { code: 'AbpAdmin:RolePermissionNameAmbiguous' } },
        },
      },
      /当前租户存在同名角色/,
    ],
  ] as const)(
    '读取的角色不可唯一识别时不提供写入入口',
    async (error, notice) => {
      api.getRolePermissions.mockRejectedValueOnce(error);
      renderEditor();
      expect(await screen.findByText(notice)).toBeInTheDocument();
      expect(saveButton()).toBeDisabled();
      expect(api.updateRolePermissions).not.toHaveBeenCalled();
    },
  );

  it('写回执丢失时先刷新会话，核对成功后再次同步且只提交一次', async () => {
    api.updateRolePermissions.mockRejectedValueOnce(
      new Error('network failure'),
    );
    const { onClose, onRefreshSession } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));

    fireEvent.click(saveButton());
    const verifyButton = await screen.findByRole('button', {
      name: '重新核对',
    });
    expect(screen.getByText(/提交结果待核实/)).toBeInTheDocument();
    expect(screen.queryByText(/尚未保存/)).toBeNull();
    expect(screen.queryByRole('button', { name: '保存变更' })).toBeNull();
    expect(onRefreshSession).toHaveBeenCalledTimes(1);
    expect(onClose).not.toHaveBeenCalled();

    api.getRolePermissions.mockResolvedValue(snapshot([ordersEdit]));
    fireEvent.click(verifyButton);
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(onRefreshSession).toHaveBeenCalledTimes(2);
    expect(api.updateRolePermissions).toHaveBeenCalledTimes(1);
  });

  it('服务端只应用部分变更时保留尚未生效的可编辑草稿', async () => {
    api.updateRolePermissions.mockImplementationOnce(async () => {
      api.getRolePermissions.mockResolvedValue(snapshot([ordersEdit]));
    });
    const { onClose, onRefreshSession } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    fireEvent.change(screen.getByLabelText('搜索权限'), {
      target: { value: '查看设置' },
    });
    fireEvent.click(await screen.findByRole('checkbox', { name: '查看设置' }));

    fireEvent.click(saveButton());
    expect(await screen.findByText(/核对发现 1 项未生效/)).toBeInTheDocument();
    expect(screen.getByText('撤销 1 项')).toBeInTheDocument();
    expect(permission('查看设置')).not.toBeChecked();
    expect(saveButton()).toBeEnabled();
    expect(onRefreshSession).toHaveBeenCalledTimes(1);
    expect(onClose).not.toHaveBeenCalled();
    expect(api.updateRolePermissions).toHaveBeenCalledTimes(1);
  });

  it('写入有回执但核对返回 403 时保留已提交状态和核对入口', async () => {
    api.updateRolePermissions.mockImplementationOnce(async () => {
      api.getRolePermissions.mockRejectedValueOnce({
        response: { status: 403 },
      });
    });
    const { onClose, onRefreshSession } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));

    fireEvent.click(saveButton());
    expect(
      await screen.findByText(/已提交，无法核对角色权限/),
    ).toBeInTheDocument();
    expect(screen.getByText('本次改动 · 新增 1 项')).toBeVisible();
    expect(screen.queryByText(/尚未保存/)).toBeNull();
    expect(screen.getByRole('button', { name: '重新核对' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: '保存变更' })).toBeNull();
    expect(onRefreshSession).toHaveBeenCalledTimes(1);
    expect(onClose).not.toHaveBeenCalled();
    expect(api.updateRolePermissions).toHaveBeenCalledTimes(1);
  });

  it('关闭含未保存变更的编辑器前需要确认放弃', async () => {
    const { onClose, onRefreshSession } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));

    fireEvent.click(screen.getByRole('button', { name: /关\s*闭/ }));
    const discardButton = await screen.findByRole('button', {
      name: '放弃变更',
    });
    expect(onClose).not.toHaveBeenCalled();

    fireEvent.click(discardButton);
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
    expect(onRefreshSession).not.toHaveBeenCalled();
  });

  it('其他管理员已完成相同变更时刷新当前会话，省去重复写入', async () => {
    const { onRefreshSession, onClose } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    api.getRolePermissions.mockResolvedValue(snapshot([ordersEdit]));
    fireEvent.click(saveButton());
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(onRefreshSession).toHaveBeenCalledTimes(1);
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
  });

  it('发送前发现同租户已换账号，结束编辑并明确提示', async () => {
    const { onRefreshSession } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    api.getRolePermissions.mockRejectedValueOnce(
      new RequestSessionContextChangedError('user'),
    );
    fireEvent.click(saveButton());
    await screen.findByText(/登录账号已更换/);
    expect(saveButton()).toBeDisabled();
    expect(api.updateRolePermissions).not.toHaveBeenCalled();
    expect(onRefreshSession).not.toHaveBeenCalled();
  });

  it('重复导航仅打开一个确认框，取消时保留草稿', async () => {
    const { onClose } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    const navigate = api.block.mock.lastCall?.[0];
    const transition = {
      location: {
        pathname: '/administration/identity/roles',
        search: '?page=2',
      },
      retry: vi.fn(),
    };
    const nextTransition = {
      location: { ...transition.location, search: '?page=3' },
      retry: vi.fn(),
    };
    act(() => {
      navigate(transition);
      navigate(nextTransition);
    });
    fireEvent.click(await screen.findByRole('button', { name: '继续编辑' }));
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: '继续编辑' })).toBeNull();
    });
    expect(onClose).not.toHaveBeenCalled();
    expect(transition.retry).not.toHaveBeenCalled();
    expect(nextTransition.retry).not.toHaveBeenCalled();
    expect(permission('编辑订单')).toBeChecked();

    act(() => navigate(transition));
    fireEvent.click(await screen.findByRole('button', { name: '放弃变更' }));
    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1));
    expect(transition.retry).toHaveBeenCalledTimes(1);
    expect(nextTransition.retry).not.toHaveBeenCalled();
  });

  it('编辑器卸载时取消导航确认和拦截', async () => {
    const unblock = vi.fn();
    api.block.mockReturnValue(unblock);
    const { removeEditor } = renderEditor();
    fireEvent.click(await screen.findByRole('checkbox', { name: '编辑订单' }));
    const navigate = api.block.mock.lastCall?.[0];
    const retry = vi.fn();
    act(() => navigate({ location: { pathname: '/welcome' }, retry }));
    await screen.findByRole('button', { name: '继续编辑' });

    removeEditor();
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: '继续编辑' })).toBeNull();
    });
    expect(unblock).toHaveBeenCalledTimes(1);
    expect(retry).not.toHaveBeenCalled();
  });
});
