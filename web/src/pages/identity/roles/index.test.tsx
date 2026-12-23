import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  createRole,
  deleteRole,
  type IdentityRoleDto,
  queryRoles,
  queryRoleUsage,
  queryRoleUsers,
  updateRole,
} from '@/abp/identity';

import Page from './index';

const harness = vi.hoisted(() => ({ form: vi.fn() }));
let params: URLSearchParams;
let locationState: Record<string, unknown>;
const setParams = vi.fn();
let access: Record<string, boolean>;
let role: IdentityRoleDto;
let tenantId: string | undefined;
let generation: number;
const writeContext = { expectedUserId: 'operator', expectedTenantId: null };
const regularRole: IdentityRoleDto = {
  id: 'r-1',
  name: 'manager',
  isDefault: true,
  isPublic: true,
  concurrencyStamp: 'stamp',
};

vi.mock('@/hooks/useMenuPaths', () => ({
  useMenuPaths: () =>
    new Set([
      '/administration/identity/users',
      '/administration/identity/organization-units',
    ]),
}));
vi.mock('@umijs/max', () => ({
  Link: ({ to, children }: { to: string; children: React.ReactNode }) => (
    <a href={to}>{children}</a>
  ),
  useAccess: () => ({ canManageRoles: true, ...access }),
  useSearchParams: () => [params, setParams],
  useLocation: () => ({ state: locationState }),
  useModel: () => ({
    initialState: {
      currentUser: { userid: 'operator' },
      currentTenant: { id: tenantId },
      sessionGeneration: generation,
    },
  }),
}));
vi.mock('@/abp/identity', () => ({
  queryRoles: vi.fn(),
  queryRoleUsers: vi.fn(),
  queryRoleUsage: vi.fn(),
  createRole: vi.fn(),
  updateRole: vi.fn(),
  deleteRole: vi.fn(),
  getRoles: vi.fn(),
}));
vi.mock('@/components/IdentityOrgHelp', () => ({
  identityOrgHelpHeader: () => ({}),
}));
vi.mock('./components/RolePermissionEditor', () => ({
  default: ({
    initialMenuId,
    initialPermissionName,
    role,
  }: {
    initialMenuId?: string;
    initialPermissionName?: string;
    role: IdentityRoleDto;
  }) => (
    <span data-button={initialPermissionName}>
      定位 {role.name} / {initialMenuId}
    </span>
  ),
}));
vi.mock('@/components/ClaimModal', () => ({
  default: () => <span>声明编辑器</span>,
}));
vi.mock('@/components/DataScopeModal', () => ({
  default: ({
    open,
    title,
    allowEmployee,
  }: {
    open: boolean;
    title: string;
    allowEmployee?: boolean;
  }) => (open && allowEmployee ? <span>{title}</span> : null),
}));
vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: any) => children,
  ModalForm: (props: any) => {
    harness.form(props);
    return (
      <>
        {props.trigger}
        {props.children}
      </>
    );
  },
  ProFormText: ({ label, disabled }: any) => (
    <input aria-label={label} disabled={disabled} />
  ),
  ProFormTextArea: ({ label }: any) => <textarea aria-label={label} />,
  ProFormSwitch: ({ label }: any) => (
    <input type="checkbox" aria-label={label} />
  ),
}));

const renderPage = () => (
  <App>
    <Page />
  </App>
);
async function mountPage() {
  const view = render(renderPage());
  await screen.findByText(role.name);
  return view;
}

function roleActions() {
  return screen.getByRole('cell', {
    name: /编辑|直接成员|更多|查看权限|菜单权限|取消自动分配/,
  });
}

describe('角色管理常规流程', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    params = new URLSearchParams();
    locationState = { menuTitle: '订单管理' };
    generation = 1;
    tenantId = undefined;
    role = { ...regularRole };
    vi.mocked(queryRoles).mockImplementation(async () => ({
      items: [role],
      totalCount: 1,
    }));
    access = {
      canCreateRoles: true,
      canUpdateRoles: true,
      canDeleteRoles: true,
      canManageRolePermissions: true,
      canManageClaimTypes: true,
      canManageUsers: true,
    };
  });

  it('使用情况归并直授与继承，保留无人部门，撤权后只提供直接名单', async () => {
    access.canManageOrganizationUnits = access.canManageUsers = true;
    vi.mocked(queryRoleUsage).mockResolvedValue({
      items: [
        {
          id: 'staff',
          displayName: '李工',
          isDirect: true,
          departmentIds: ['one'],
        },
      ],
      totalCount: 1,
      holderCount: 3,
      directCount: 2,
      departments: [
        { id: 'one', displayName: '研发部' },
        { id: 'two', displayName: '测试部' },
      ],
    });
    const view = await mountPage();
    expect(queryRoleUsage).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText('使用情况'));
    const panel = within(await screen.findByRole('dialog'));
    expect(await panel.findByText('可见员工中有 3 人持有')).toBeVisible();
    expect(panel.getByText('直接授予 2 人')).toBeVisible();
    expect(panel.getByText('使用部门 2 个')).toBeVisible();
    expect(await panel.findByRole('link', { name: '李工' })).toHaveAttribute(
      'href',
      '/administration/identity/users?employeeId=staff',
    );
    expect(panel.getByText('直接授予')).toBeVisible();
    expect(panel.getByRole('link', { name: '研发部' })).toHaveAttribute(
      'href',
      '/administration/identity/organization-units?departmentId=one',
    );
    expect(panel.queryByText('测试部')).toBeNull();
    fireEvent.click(panel.getByText('查看全部使用部门'));
    await waitFor(() => expect(panel.getByText('测试部')).toBeVisible());
    access = { canManageUsers: true };
    view.rerender(renderPage());
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(await screen.findByText('直接成员')).toBeVisible();
    expect(screen.queryByText('使用情况')).toBeNull();
  });

  it('列表保留编辑和菜单权限，直接成员和声明可从更多打开', async () => {
    await mountPage();
    expect(roleActions().textContent).toBe('编辑菜单权限更多');
    expect(screen.queryByText('数据范围')).toBeNull();
    expect(screen.queryByText('功能权限')).toBeNull();
    fireEvent.click(screen.getByText('更多'));
    expect(
      await screen.findByRole('menuitem', { name: '直接成员' }),
    ).toBeTruthy();
    expect(await screen.findByText('身份属性')).toBeTruthy();
    fireEvent.click(screen.getByText('删除角色'));
    const confirm = await screen.findByRole('dialog');
    expect(confirm).toHaveTextContent('确认删除角色「manager」？');
    expect(confirm).toHaveTextContent(/解除用户和部门绑定/);
    expect(deleteRole).not.toHaveBeenCalled();
    fireEvent.click(within(confirm).getByRole('button', { name: /取\s*消/ }));
  });

  it('角色只读时关闭声明和删除确认框，只显示直接成员', async () => {
    const view = await mountPage();
    fireEvent.click(screen.getByText('更多'));
    fireEvent.click(await screen.findByText('身份属性'));
    expect(screen.getByText('声明编辑器')).toBeVisible();
    access.canManageClaimTypes = false;
    view.rerender(renderPage());
    expect(screen.queryByText('声明编辑器')).toBeNull();
    fireEvent.click(await screen.findByText('更多'));
    fireEvent.click(await screen.findByText('删除角色'));
    expect(await screen.findByRole('dialog')).toHaveTextContent('删除角色');
    access = { canManageUsers: true };
    view.rerender(renderPage());
    expect(screen.queryByRole('dialog')).toBeNull();
    await screen.findByText('直接成员');
    expect(roleActions().textContent).toBe('直接成员');
    expect(deleteRole).not.toHaveBeenCalled();
    access.canManageRoles = false;
    view.rerender(renderPage());
    expect(screen.queryByText('直接成员')).toBeNull();
  });

  it('邮箱权限变化会卸载成员抽屉，重新打开时只显示新响应并重置条件', async () => {
    access = {
      canManageUsers: true,
      canViewEmployeeContact: true,
      canViewEmployeeSecurity: true,
    };
    const member = {
      id: 'staff',
      userName: 'user1',
      nickname: '测试员工',
      name: null,
      phoneNumber: null,
      lockoutEnd: '2099-01-01T00:00:00Z',
      isActive: true,
      creationTime: '2026-12-21T00:00:00Z',
    };
    vi.mocked(queryRoleUsers).mockResolvedValue({
      items: [{ ...member, email: 'employee@example.test' }],
      totalCount: 1,
    });
    const view = await mountPage();
    fireEvent.click(screen.getByText('直接成员'));
    await screen.findByText('employee@example.test');
    expect(screen.getByText('已锁定')).toBeVisible();
    const drawer = screen.getByRole('dialog');
    const input = within(drawer).getByLabelText('搜索角色直接成员');
    fireEvent.change(input, { target: { value: 'employee' } });
    fireEvent.keyDown(input, { key: 'Enter', keyCode: 13 });
    await waitFor(() =>
      expect(queryRoleUsers).toHaveBeenLastCalledWith(
        role.id,
        expect.objectContaining({ keyword: 'employee' }),
        expect.any(AbortSignal),
      ),
    );
    access = { canManageUsers: true, canUpdateUsers: true };
    view.rerender(renderPage());
    expect(screen.queryByText('employee@example.test')).toBeNull();
    expect(screen.queryByRole('dialog')).toBeNull();
    vi.mocked(queryRoleUsers).mockResolvedValue({
      items: [{ ...member, email: 'e***@example.test' }],
      totalCount: 1,
    });
    fireEvent.click(await screen.findByText('直接成员'));
    await screen.findByText('e***@example.test');
    expect(screen.queryByText('已锁定')).toBeNull();
    expect(screen.getByText('启用')).toBeVisible();
    expect(screen.getByLabelText('搜索角色直接成员')).toHaveValue('');
    expect(
      vi.mocked(queryRoleUsers).mock.lastCall?.[1].keyword,
    ).toBeUndefined();
    fireEvent.click(
      within(screen.getByRole('dialog')).getByRole('button', {
        name: /筛\s*选/,
      }),
    );
    await screen.findByLabelText('昵称');
    expect(screen.queryByLabelText('邮箱')).toBeNull();
    access.canManageUsers = false;
    view.rerender(renderPage());
    await screen.findByText(role.name);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(screen.queryByText('直接成员')).toBeNull();
    expect(screen.queryByText('使用情况')).toBeNull();
  });

  it('员工和业务数据范围独立于菜单权限，撤销范围管理权后不再显示先前的编辑器', async () => {
    access = { canManageRoleDataScopes: true };
    const view = await mountPage();
    expect(screen.queryByText('菜单权限')).toBeNull();
    fireEvent.click(screen.getByText('更多'));
    fireEvent.click(await screen.findByText('数据范围'));
    expect(screen.getByText('数据范围 - manager')).toBeVisible();
    access.canManageRoleDataScopes = false;
    view.rerender(renderPage());
    expect(screen.queryByText('数据范围 - manager')).toBeNull();
    access.canManageRoleDataScopes = true;
    view.rerender(renderPage());
    expect(screen.queryByText('数据范围 - manager')).toBeNull();
  });

  it('从菜单跳转后仍需选角色，可单独取消定位并保留其他查询参数', async () => {
    params = new URLSearchParams('menuId=orders&view=all');
    await mountPage();
    expect(screen.getByText(/定位到「订单管理」/)).toBeVisible();
    expect(screen.queryByText('定位 manager / orders')).toBeNull();
    fireEvent.click(screen.getByText('菜单权限'));
    expect(screen.getByText('定位 manager / orders')).toBeVisible();
    fireEvent.click(screen.getByText('取消定位'));
    expect(setParams.mock.calls[0][0].toString()).toBe('view=all');
  });

  it('按钮跳转只给当前选择的角色定位，取消菜单定位后不沿用旧按钮', async () => {
    params = new URLSearchParams('menuId=orders');
    locationState = {
      menuTitle: '订单管理',
      menuPath: '/orders',
      permissionName: 'Orders.Edit',
      permissionTitle: '编辑订单',
    };
    const other = { ...regularRole, id: 'other', name: '审计员' };
    vi.mocked(queryRoles).mockResolvedValueOnce({
      items: [role, other],
      totalCount: 2,
    });
    const { rerender } = await mountPage();
    expect(screen.getByText(/订单管理 › 编辑订单/)).toBeVisible();
    expect(screen.queryByText(/定位 manager/)).toBeNull();
    fireEvent.click(
      within(screen.getByRole('row', { name: /manager/ })).getByText(
        '菜单权限',
      ),
    );
    expect(screen.getByText('定位 manager / orders')).toHaveAttribute(
      'data-button',
      'Orders.Edit',
    );
    fireEvent.click(
      within(screen.getByRole('row', { name: /审计员/ })).getByText('菜单权限'),
    );
    expect(screen.queryByText(/定位 manager/)).toBeNull();
    expect(screen.getByText('定位 审计员 / orders')).toHaveAttribute(
      'data-button',
      'Orders.Edit',
    );
    params = new URLSearchParams();
    rerender(renderPage());
    expect(screen.getByText(/定位 审计员/)).not.toHaveAttribute('data-button');
  });

  it('没有声明类型查询权限时不显示声明入口', async () => {
    access.canManageClaimTypes = false;
    await mountPage();
    fireEvent.click(screen.getByText('更多'));
    expect(await screen.findByText('删除角色')).toBeTruthy();
    expect(screen.queryByText('身份属性')).toBeNull();
  });

  it('仅明确选择后才进入新角色权限，创建提交不混入授权参数', async () => {
    await mountPage();
    const form = harness.form.mock.calls
      .map(([p]) => p)
      .find((p) => p.title === '新建角色');
    expect(screen.getAllByLabelText('创建后配置菜单权限')).toHaveLength(1);
    expect(form.initialValues.configurePermissions).toBe(false);
    vi.mocked(createRole).mockResolvedValueOnce({
      id: 'new-id',
      name: '报表专员',
    });
    await act(() =>
      form.onFinish({ name: '报表专员', configurePermissions: true }),
    );
    expect(createRole).toHaveBeenCalledExactlyOnceWith(
      {
        name: '报表专员',
        isDefault: false,
        isPublic: false,
        extraProperties: { Remark: '' },
      },
      writeContext,
    );
    expect(screen.queryByText(/定位 报表专员/)).toBeNull();
    act(() => form.modalProps.afterClose());
    expect(screen.getByText(/定位 报表专员/)).toBeVisible();
  });

  it('只有创建权时不显示后续授权操作，表单附带选项也不会生效', async () => {
    access = { canCreateRoles: true };
    await mountPage();
    expect(screen.queryByLabelText('创建后配置菜单权限')).toBeNull();
    const form = harness.form.mock.calls
      .map(([p]) => p)
      .find((p) => p.title === '新建角色');
    vi.mocked(createRole).mockResolvedValueOnce({
      id: 'new-id',
      name: '报表专员',
    });
    await act(() =>
      form.onFinish({ name: '报表专员', configurePermissions: true }),
    );
    act(() => form.modalProps.afterClose());
    expect(screen.queryByText(/定位 报表专员/)).toBeNull();
  });

  it('在创建期间切换会话，迟到的回执不打开授权树', async () => {
    const view = await mountPage();
    const form = harness.form.mock.calls
      .map(([p]) => p)
      .find((p) => p.title === '新建角色');
    let resolve!: (role: IdentityRoleDto) => void;
    vi.mocked(createRole).mockImplementationOnce(
      () =>
        new Promise((ok) => {
          resolve = ok;
        }),
    );
    const done = form.onFinish({
      name: '报表专员',
      configurePermissions: true,
    });
    generation++;
    view.rerender(
      <App>
        <Page />
      </App>,
    );
    await act(async () => {
      resolve({ id: 'new-id', name: '报表专员' });
      await done;
      form.modalProps.afterClose();
    });
    expect(screen.queryByText(/定位 报表专员/)).toBeNull();
  });

  it('编辑中角色已被他人删除时由页面提示并关闭旧表单', async () => {
    await mountPage();
    const form = harness.form.mock.calls
      .map(([props]) => props)
      .find((props) => props.title === '编辑角色');
    vi.mocked(updateRole).mockRejectedValueOnce({ response: { status: 404 } });
    await act(async () => {
      expect(await form.onFinish({ name: 'manager' })).toBe(true);
    });
    expect(
      await screen.findByText('角色已不存在，正在刷新列表。'),
    ).toBeVisible();
  });

  it('普通表单不暴露公开角色身份，改名仍保留原有默认和公开设置', async () => {
    await mountPage();
    const form = harness.form.mock.calls
      .map(([props]) => props)
      .find((props) => props.title === '编辑角色');
    await act(() => form.onFinish({ name: 'renamed' }));
    expect(screen.queryByLabelText('公开角色身份')).toBeNull();
    expect(screen.getAllByLabelText('保留旧版默认角色标记')).toHaveLength(1);
    expect(
      screen.getByRole('cell', { name: new RegExp(role.name) }),
    ).toHaveTextContent('旧版默认角色');
    expect(updateRole).toHaveBeenCalledWith(
      'r-1',
      {
        name: 'renamed',
        isDefault: true,
        isPublic: true,
        concurrencyStamp: 'stamp',
        extraProperties: { Remark: '' },
      },
      writeContext,
    );
  });

  it('新角色缺省不开公开身份，取消注册默认不会改写隐藏的公开属性', async () => {
    await mountPage();
    const forms = harness.form.mock.calls.map(([props]) => props);
    await act(() =>
      forms
        .find((props) => props.title === '新建角色')
        .onFinish({ name: 'staff', remark: '  查看报表  ' }),
    );
    expect(createRole).toHaveBeenCalledWith(
      {
        name: 'staff',
        isDefault: false,
        isPublic: false,
        extraProperties: { Remark: '查看报表' },
      },
      writeContext,
    );
    await act(() =>
      forms
        .find((props) => props.title === '编辑角色')
        .onFinish({ name: 'manager', isDefault: false, isPublic: false }),
    );
    expect(updateRole).toHaveBeenLastCalledWith(
      'r-1',
      expect.objectContaining({ isDefault: false, isPublic: true }),
      writeContext,
    );
  });

  it('普通系统角色只可编辑备注，不误认为内置管理员', async () => {
    role = {
      ...role,
      isStatic: true,
      extraProperties: { Remark: '系统角色' },
    };
    await mountPage();
    expect(roleActions().textContent).toContain('编辑备注');
    expect(within(roleActions()).getByLabelText('名称')).toHaveProperty(
      'disabled',
      true,
    );
    expect(screen.queryByLabelText('保留旧版默认角色标记')).toBeNull();
    expect(screen.getByText('菜单权限')).toBeVisible();
    expect(screen.queryByText('平台超级管理员')).toBeNull();
    const form = harness.form.mock.calls
      .map(([props]) => props)
      .find((props) => props.title === '编辑备注');
    expect(form.initialValues.remark).toBe('系统角色');
    await act(() =>
      form.onFinish({ name: 'ignored', isDefault: false, remark: '   ' }),
    );
    expect(updateRole).toHaveBeenCalledWith(
      'r-1',
      {
        name: 'manager',
        isDefault: true,
        isPublic: true,
        concurrencyStamp: 'stamp',
        extraProperties: { Remark: '' },
      },
      writeContext,
    );
  });

  it.each([
    { id: undefined, name: 'admin', label: '平台超级管理员' },
    { id: 'tenant-1', name: 'ADMIN', label: '租户管理员' },
  ])(
    '$label 只能查看权限，旧数据缺少系统标记时也不可改名、删除或设为注册自动分配',
    async ({ id, name, label }) => {
      tenantId = id;
      access.canManageClaimTypes = false;
      access.canManageRoleDataScopes = true;
      role = { ...role, name, isStatic: false, isDefault: false };
      await mountPage();
      expect(
        screen.getByRole('cell', { name: new RegExp(role.name) }),
      ).toHaveTextContent(label);
      const row = within(roleActions());
      expect(row.queryByLabelText('保留旧版默认角色标记')).toBeNull();
      expect(row.getByLabelText('名称')).toBeDisabled();
      expect(row.queryByText('菜单权限')).toBeNull();
      fireEvent.click(row.getByText('查看权限'));
      expect(screen.getByText(new RegExp(`定位 ${name}`))).toBeVisible();
      expect(row.queryByText('更多')).toBeNull();
      expect(screen.queryByText('删除角色')).toBeNull();
      const form = harness.form.mock.calls
        .map(([props]) => props)
        .find((props) => props.title === '编辑备注');
      await act(() =>
        form.onFinish({ name: 'ignored', isDefault: true, remark: '内置' }),
      );
      expect(updateRole).toHaveBeenCalledWith(
        role.id,
        expect.objectContaining({ name, isDefault: false, isPublic: true }),
        { ...writeContext, expectedTenantId: id ?? null },
      );
    },
  );

  it('旧库误把 admin 设为注册自动分配时，明确允许关闭并保留其他配置', async () => {
    role = { ...role, name: 'admin', isStatic: true };
    await mountPage();
    expect(
      screen.getByRole('cell', { name: new RegExp(role.name) }),
    ).toHaveTextContent('旧版默认角色');
    expect(screen.getByText('取消自动分配')).toBeVisible();
    expect(screen.getByRole('alert')).toHaveTextContent(
      '后台自助注册已关闭。保存后将清除旧设置，已有成员仍需另行核对。',
    );
    const form = harness.form.mock.calls
      .map(([props]) => props)
      .find((props) => props.title === '取消自动分配');
    expect(form.initialValues.isDefault).toBe(false);
    await act(() => form.onFinish(form.initialValues));
    expect(updateRole).toHaveBeenCalledWith(
      role.id,
      expect.objectContaining({
        name: 'admin',
        isDefault: false,
        isPublic: true,
        concurrencyStamp: 'stamp',
      }),
      writeContext,
    );
  });

  it('创建及重命名时保留内置管理员名称', async () => {
    await mountPage();
    for (const [form] of harness.form.mock.calls) {
      await act(() => form.onFinish({ name: 'Admin', isDefault: true }));
    }
    expect(createRole).not.toHaveBeenCalled();
    expect(updateRole).not.toHaveBeenCalled();
  });

  it('菜单权限与角色更新独立控制，查看者不显示写入口', async () => {
    access = { canManageRolePermissions: true };
    await mountPage();
    expect(roleActions().textContent).toBe('菜单权限');
    expect(queryRoleUsers).not.toHaveBeenCalled();
    expect(screen.queryByText('新建角色')).toBeNull();
  });
});
