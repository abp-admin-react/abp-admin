import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App as AntdApp, ConfigProvider } from 'antd';
import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as identity from '@/abp/identity';
import {
  querySecurityLogs,
  querySessions,
  revokeAllSessionsByUser,
} from '@/abp/identityAdmin';
import type { PagedResult } from '@/abp/types';
import { refreshEmployeeDirectory } from '@/hooks/useEmployeeDirectoryRefresh';
import Page from './index';

const fullAccess = {
  canViewEmployeeContact: true,
  canViewEmployeeSecurity: true,
  canExportUsers: true,
  canCreateUsers: true,
  canUpdateUsers: true,
  canDeleteUsers: true,
  canManageUserRoles: true,
  canManageUserPermissions: true,
};
let access: Record<string, boolean>;
let row: identity.IdentityUserGridRowDto;
const menuPaths = new Set<string>();
let search = '';
const viewer = {
  initialState: { currentUser: { userid: 'u-admin' }, dataScopeVersion: 'all' },
};

vi.mock('@umijs/max', () => ({
  Link: ({ to, children }: { to: string; children: ReactNode }) => (
    <a href={to}>{children}</a>
  ),
  useAccess: () => ({ canManageUsers: true, ...access }),
  useModel: () => viewer,
  useSearchParams: () => [new URLSearchParams(search)],
}));
vi.mock('@/hooks/useMenuPaths', () => ({ useMenuPaths: () => menuPaths }));
vi.mock('@/abp/identityAdmin', () => ({
  querySecurityLogs: vi.fn(),
  querySessions: vi.fn(),
  revokeAllSessionsByUser: vi.fn(),
}));
vi.mock('@/abp/identity', async (original) => ({
  ...(await original<typeof import('@/abp/identity')>()),
  queryIdentityUsers: vi.fn(),
  getEmployeeDepartments: vi.fn(),
  getUserDirectRoleNames: vi.fn(),
  getUserEffectiveRoleNames: vi.fn(),
  updateUser: vi.fn(),
  exportIdentityUserQuery: vi.fn(),
  getUserExportFiles: vi.fn(),
  downloadExportFile: vi.fn(),
  getAssignableRoles: vi.fn(),
  getTwoFactorStatuses: vi.fn(),
  deleteUser: vi.fn(),
}));
vi.mock('@/abp/account', () => ({ impersonateUser: vi.fn() }));
vi.mock('@/abp/oidc', () => ({ applyImpersonatedTokens: vi.fn() }));
vi.mock('@/components/ClaimModal', () => ({ default: () => null }));
vi.mock('@/components/PermissionModal', () => ({
  default: ({ open }: { open: boolean }) =>
    open ? <span>额外权限编辑器</span> : null,
}));
vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: { children: ReactNode }) => (
    <main>{children}</main>
  ),
}));

function renderPage() {
  return render(
    <AntdApp>
      <Page />
    </AntdApp>,
  );
}

const query = vi.mocked(identity.queryIdentityUsers);
const last = () => query.mock.lastCall?.[0];
const heading = (name: string) =>
  screen.queryByRole('columnheader', { name: new RegExp(name) });
const cell = async () =>
  within(
    (await screen.findByText('alice')).closest('tr') as HTMLTableRowElement,
  );
async function loaded() {
  const view = renderPage();
  await screen.findByText('alice');
  return view;
}
async function openFilters() {
  fireEvent.click(screen.getByRole('button', { name: /^筛\s*选/ }));
  await screen.findByText('应用筛选');
}
async function choose(label: string, value: string) {
  fireEvent.mouseDown(screen.getByRole('combobox', { name: label }));
  fireEvent.click(
    await screen.findByText(value, {
      selector: '.ant-select-item-option-content',
    }),
  );
}
async function enable(...labels: string[]) {
  fireEvent.click(screen.getByRole('button', { name: '列设置' }));
  for (const name of labels)
    fireEvent.click(await screen.findByRole('checkbox', { name }));
  fireEvent.click(screen.getByRole('button', { name: '列设置' }));
}
describe('员工账号列表', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    menuPaths.clear();
    search = '';
    viewer.initialState.currentUser.userid = 'u-admin';
    viewer.initialState.dataScopeVersion = 'all';
    access = { ...fullAccess };
    row = {
      id: 'u-1',
      userName: 'legacy-login',
      nickname: 'alice',
      employeeVersion: 'v1',
      memberId: null,
      admission: 'enabled',
      isBuiltIn: false,
      canViewContact: true,
      canViewSecurity: true,
      canUpdate: true,
      canExport: true,
      canDelete: true,
      canManageAccess: true,
      canManageDepartments: true,
      canManageRoles: true,
      canManagePermissions: true,
      canImpersonate: true,
      email: 'alice@example.test',
      name: 'Alice',
      surname: null,
      emailConfirmed: false,
      phoneNumber: null,
      phoneNumberConfirmed: false,
      isActive: true,
      lockoutEnabled: true,
      accessFailedCount: 0,
      lockoutEnd: null,
      creationTime: '2026-01-01T00:00:00Z',
      lastPasswordChangeTime: null,
      concurrencyStamp: 'stamp',
      isLocked: false,
      status: 'active',
      twoFactorEnabled: true,
    };

    query.mockImplementation(async () => ({ items: [row], totalCount: 121 }));
    vi.mocked(identity.getAssignableRoles).mockResolvedValue({ items: [] });
    vi.mocked(identity.getUserDirectRoleNames).mockResolvedValue({ items: [] });
    vi.mocked(identity.getUserEffectiveRoleNames).mockResolvedValue([]);
    vi.mocked(querySessions).mockResolvedValue({ items: [], totalCount: 0 });
    vi.mocked(querySecurityLogs).mockResolvedValue({
      items: [],
      totalCount: 0,
    });
  });

  it('从关联会员定位员工，首个查询就按 ID 精确筛选，清空后可查看其他员工', async () => {
    const id = '11111111-1111-4111-a111-111111111111';
    search = `?employeeId=${id}`;
    await loaded();
    expect(query.mock.calls[0][0].filters).toEqual([
      { field: 'id', join: 'and', conditions: [{ op: 'eq', value: id }] },
    ]);
    fireEvent.click(screen.getByText('清空筛选'));
    await waitFor(() => expect(last()?.filters).toEqual([]));
  });

  it.each([
    [true, true, true],
    [true, false, false],
    [false, true, false],
  ])(
    '仅有会员授权 %s 且菜单可见 %s 才提供关联会员入口',
    async (granted, visible, expected) => {
      access.canViewMembers = granted;
      row.memberId = 'member-a';
      vi.mocked(identity.getUserDirectRoleNames).mockResolvedValue({
        items: [],
      });
      if (visible) menuPaths.add('/administration/members');
      await loaded();
      fireEvent.click((await cell()).getByText('更多'));
      await screen.findByText('额外权限');
      const link = screen.queryByRole('link', { name: '查看关联会员' });
      if (expected)
        expect(link).toHaveAttribute(
          'href',
          '/administration/members?memberId=member-a',
        );
      else expect(link).toBeNull();
      fireEvent.click(screen.getByText('alice'));
      const drawer = within(await screen.findByRole('dialog'));
      const detailLink = drawer.queryByRole('link', { name: '查看关联会员' });
      if (expected)
        expect(detailLink).toHaveAttribute(
          'href',
          '/administration/members?memberId=member-a',
        );
      else expect(detailLink).toBeNull();
    },
  );

  it('昵称详情按需读取部门和直授，保留重叠的来源，列出准入与账号阻断原因', async () => {
    access.canManageOrganizationUnits =
      access.canManageOrganizationUnitMembers = true;
    menuPaths.add('/administration/identity/organization-units');
    row = { ...row, isLocked: true, admission: 'revoked' };
    vi.mocked(identity.getEmployeeDepartments).mockResolvedValue([
      {
        id: 'ou-a',
        code: '1',
        displayName: '设计',
        roleNames: ['reader'],
        isMember: true,
      },
      {
        id: 'ou-b',
        code: '2',
        displayName: '人事',
        roleNames: ['hr'],
        isMember: false,
      },
    ]);
    vi.mocked(identity.getUserDirectRoleNames).mockResolvedValue({
      items: ['reader'],
    });
    await loaded();
    expect(identity.getEmployeeDepartments).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText('alice'));
    const detail = within(await screen.findByRole('dialog'));
    expect(await detail.findByText(/账号已冻结、已撤销后台准入/)).toBeVisible();
    expect(await detail.findByRole('link', { name: '设计' })).toHaveAttribute(
      'href',
      '/administration/identity/organization-units?departmentId=ou-a',
    );
    expect(detail.getAllByText(/reader/)).toHaveLength(2);
    expect(detail.queryByText('人事')).toBeNull();
    expect(identity.getUserDirectRoleNames).toHaveBeenCalledExactlyOnceWith(
      row.id,
    );
    vi.mocked(identity.getEmployeeDepartments).mockResolvedValue([
      {
        id: 'ou-b',
        code: '2',
        displayName: '人事',
        roleNames: ['hr'],
        isMember: true,
      },
    ]);
    row = { ...row };
    act(refreshEmployeeDirectory);
    await detail.findByRole('link', { name: '人事' });
    expect(detail.queryByText('设计')).toBeNull();
  });

  it('只读详情不请求编辑或授予接口，不能把不可见的角色视为空', async () => {
    access = {};
    row = {
      ...row,
      status: 'locked',
      isLocked: true,
      email: 'a***@example.test',
    };
    await loaded();
    expect(screen.queryByText('已冻结')).toBeNull();
    fireEvent.click(screen.getByText('alice'));
    const detail = within(await screen.findByRole('dialog'));
    expect(detail.getAllByText('无权核实')).toHaveLength(2);
    expect(identity.getEmployeeDepartments).not.toHaveBeenCalled();
    expect(identity.getUserDirectRoleNames).not.toHaveBeenCalled();
    expect(detail.queryByText('登录与安全')).toBeNull();
    expect(detail.queryByText('安全信息')).toBeNull();
    expect(detail.queryByText(/账号已冻结/)).toBeNull();
    expect(detail.getByText('a***@example.test')).toBeVisible();
  });

  it('仅能查看联系方式时可以筛选并排序邮箱，不显示安全列和编辑操作', async () => {
    access = { canViewEmployeeContact: true };
    await loaded();
    fireEvent.click(screen.getByRole('columnheader', { name: /邮箱/ }));
    await waitFor(() => expect(last()?.sort[0]?.field).toBe('email'));
    expect(heading('操作')).toBeNull();
    await openFilters();
    expect(screen.getByLabelText('手机号')).toBeInTheDocument();
    expect(screen.queryByLabelText('双因素')).toBeNull();
    fireEvent.change(screen.getByLabelText('邮箱'), {
      target: { value: 'alice' },
    });
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() => expect(last()?.filters[0]?.field).toBe('email'));
  });

  it('安全审计可独立查验账号，不能查看联系方式明文或修改安全设置', async () => {
    access = { canViewEmployeeSecurity: true };
    row = {
      ...row,
      email: 'a***@example.test',
      userName: '',
      phoneNumber: '138****0001',
      isLocked: true,
      status: 'locked',
      accessFailedCount: 8,
      lockoutEnd: '2031-01-02T00:00:00Z',
      lastPasswordChangeTime: '2025-03-21T00:00:00Z',
    };
    await loaded();
    expect(screen.getByText('已冻结')).toBeVisible();
    await enable('双因素');
    fireEvent.click(screen.getByRole('columnheader', { name: /双因素/ }));
    await waitFor(() =>
      expect(last()?.sort[0]?.field).toBe('twoFactorEnabled'),
    );
    await openFilters();
    expect(screen.queryByRole('textbox', { name: '邮箱' })).toBeNull();
    await choose('双因素', '是');
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() =>
      expect(last()?.filters[0]?.field).toBe('twoFactorEnabled'),
    );
    fireEvent.click(screen.getByText('alice'));
    const detail = within(await screen.findByRole('dialog'));
    expect(detail.getByText('员工详情 · alice')).toBeVisible();
    expect(detail.getByText('安全信息')).toBeVisible();
    expect(detail.getByText('手机号已确认')).toBeVisible();
    expect(detail.getByText('8')).toBeVisible();
    expect(detail.getByText(/2031/)).toBeVisible();
    expect(detail.getByText(/2025/)).toBeVisible();
    expect(detail.getByText('138****0001')).toBeVisible();
    expect(detail.queryByText('登录名')).toBeNull();
    expect(detail.queryByText('登录与安全')).toBeNull();
    expect(detail.queryByText('编辑员工')).toBeNull();
  });

  it('撤销字段权限会关闭详情、移除列设置和查询条件，编辑权不能恢复安全操作', async () => {
    access.canManageUserRoles = false;
    access.canManageSessions = true;
    menuPaths.add('/administration/identity/sessions');
    const view = await loaded();
    await enable('冻结', '双因素');
    fireEvent.click(screen.getByRole('columnheader', { name: /双因素/ }));
    await waitFor(() =>
      expect(last()?.sort[0]?.field).toBe('twoFactorEnabled'),
    );
    await openFilters();
    await choose('账号状态', '已冻结');
    fireEvent.change(screen.getByRole('textbox', { name: '邮箱' }), {
      target: { value: 'alice' },
    });
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() => expect(last()?.filters).toHaveLength(2));
    fireEvent.click(screen.getByText('alice'));
    expect(await screen.findByText('安全信息')).toBeVisible();
    access.canViewEmployeeSecurity = access.canViewEmployeeContact = false;
    row = {
      ...row,
      email: 'a***@example.test',
      isLocked: null,
      twoFactorEnabled: null,
    };
    view.rerender(
      <AntdApp>
        <Page />
      </AntdApp>,
    );
    expect(screen.queryByRole('dialog')).toBeNull();
    await screen.findByText('a***@example.test');
    expect(screen.queryByText('alice@example.test')).toBeNull();
    expect(last()?.filters).toEqual([]);
    expect(last()?.sort).toEqual([{ field: 'nickname', direction: 'asc' }]);
    expect(heading('冻结')).toBeNull();
    expect(heading('双因素')).toBeNull();
    expect((await cell()).getByText('编辑')).toBeVisible();
    expect(screen.queryByText('登录与安全')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: '列设置' }));
    await screen.findByRole('checkbox', { name: '手机号' });
    for (const label of ['邮箱已确认', '冻结', '双因素', '失败次数']) {
      expect(screen.queryByRole('checkbox', { name: label })).toBeNull();
    }
  });

  it('同事调动时按原条件重查。仍在范围内更新详情，调出后移除旧行和详情', async () => {
    access = { canViewEmployeeContact: true };
    search = '?employeeId=11111111-1111-4111-a111-111111111111';
    await loaded();
    const input = last();
    fireEvent.click(screen.getByText('alice'));
    const detail = within(await screen.findByRole('dialog'));
    expect(detail.getByText('alice@example.test')).toBeVisible();
    row = { ...row, email: 'changed@example.test' };
    act(refreshEmployeeDirectory);
    await detail.findByText('changed@example.test');
    expect(last()).toEqual(input);
    query.mockResolvedValueOnce({ items: [], totalCount: 0 });
    act(refreshEmployeeDirectory);
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(last()).toEqual(input);
    expect(screen.queryByText('changed@example.test')).toBeNull();
    expect(screen.queryByText('alice')).toBeNull();
    expect(viewer.initialState.dataScopeVersion).toBe('all');
  });

  it('目录复查失败时不能从已打开的详情继续查看旧资料', async () => {
    access = { canViewEmployeeContact: true };
    await loaded();
    fireEvent.click(screen.getByText('alice'));
    await screen.findByRole('dialog');
    query.mockRejectedValueOnce(new Error('offline'));
    act(refreshEmployeeDirectory);
    await screen.findByText('加载失败，请重试。');
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(screen.queryByText('alice@example.test')).toBeNull();
  });

  it('调离后仍在全员名单，详情换成脱敏资料，只保留新范围内的操作', async () => {
    access.canImpersonateUsers = true;
    access.canManageEmployeeAccess = true;
    access.canManageClaimTypes = true;
    await loaded();
    await enable('双因素', '失败次数');
    fireEvent.click(screen.getByText('alice'));
    const detail = within(await screen.findByRole('dialog'));
    expect(detail.getByText('安全信息')).toBeVisible();
    expect(detail.getByText('编辑员工')).toBeVisible();
    expect(detail.getByText('可按筛选条件导出')).toBeVisible();
    row = {
      ...row,
      email: 'a***@example.test',
      canViewContact: false,
      canViewSecurity: false,
      canUpdate: false,
      canManageRoles: false,
      canManageAccess: false,
      canManagePermissions: false,
      canImpersonate: false,
      canDelete: false,
      canExport: false,
      twoFactorEnabled: null,
      accessFailedCount: null,
    };
    act(refreshEmployeeDirectory);
    await detail.findByText('a***@example.test');
    expect(screen.queryByText('alice@example.test')).toBeNull();
    expect(detail.queryByText('安全信息')).toBeNull();
    expect(detail.queryByText('编辑员工')).toBeNull();
    expect(detail.getByText('不在可导出范围内')).toBeVisible();
    expect(detail.getAllByText('无权核实')).toHaveLength(2);
    const actions = await cell();
    expect(actions.queryByText('登录与安全')).toBeNull();
    expect(actions.queryByText('编辑')).toBeNull();
    expect(actions.queryByText('更多')).toBeNull();
    expect(actions.queryByText('否')).toBeNull();
    expect(actions.queryByText('0')).toBeNull();
  });

  it('调岗丢失明文权限时销毁原表单，重新编辑只能维护允许的字段', async () => {
    await loaded();
    fireEvent.click((await cell()).getByText('编辑'));
    await screen.findByRole('dialog');
    await screen.findByDisplayValue('alice@example.test');
    row = {
      ...row,
      canManageRoles: false,
      canViewContact: false,
      canViewSecurity: false,
      email: 'a***@example.test',
      lockoutEnabled: null,
    };
    act(refreshEmployeeDirectory);
    await screen.findByText('a***@example.test');
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(screen.queryByDisplayValue('alice@example.test')).toBeNull();
    expect(identity.updateUser).not.toHaveBeenCalled();
    fireEvent.click((await cell()).getByText('编辑'));
    const editor = within(await screen.findByRole('dialog'));
    const email = await editor.findByRole('textbox', { name: '邮箱' });
    await waitFor(() => expect(email).toHaveValue('a***@example.test'));
    expect(email).toBeDisabled();
    expect(screen.queryByText('直接角色')).toBeNull();
    expect(identity.getUserDirectRoleNames).toHaveBeenCalledOnce();
    row = { ...row, canUpdate: false };
    act(refreshEmployeeDirectory);
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect((await cell()).queryByText('编辑')).toBeNull();
    expect(identity.updateUser).not.toHaveBeenCalled();
  });

  it('仍有相同编辑权时保留草稿和原并发标记', async () => {
    await loaded();
    fireEvent.click((await cell()).getByText('编辑'));
    const nickname = await screen.findByDisplayValue('alice');
    fireEvent.change(nickname, { target: { value: '未保存昵称' } });
    row = { ...row, nickname: '另一人保存', concurrencyStamp: 'next' };
    act(refreshEmployeeDirectory);
    await screen.findByText('另一人保存');
    expect(nickname).toHaveValue('未保存昵称');
    fireEvent.click(
      within(screen.getByRole('dialog')).getByRole('button', {
        name: /确\s*认/,
      }),
    );
    await waitFor(() => expect(identity.updateUser).toHaveBeenCalledOnce());
    expect(vi.mocked(identity.updateUser).mock.calls[0][1]).toMatchObject({
      concurrencyStamp: 'stamp',
      extraProperties: { Nickname: '未保存昵称' },
    });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('仅撤销该员工的部门管理范围时关闭原编辑器，重新编辑不读写部门', async () => {
    access.canManageOrganizationUnits =
      access.canManageOrganizationUnitMembers = true;
    vi.mocked(identity.getEmployeeDepartments).mockResolvedValue([]);
    render(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <AntdApp>
          <Page />
        </AntdApp>
      </ConfigProvider>,
    );
    fireEvent.click((await cell()).getByText('编辑'));
    await screen.findByDisplayValue('alice@example.test');
    await waitFor(() => expect(screen.getByText('所属部门')).toBeVisible());
    expect(identity.getEmployeeDepartments).toHaveBeenCalledExactlyOnceWith(
      row.id,
    );
    row = { ...row, canManageDepartments: false };
    act(refreshEmployeeDirectory);
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    fireEvent.click(screen.getByText('alice'));
    const detail = within(await screen.findByRole('dialog'));
    expect(await detail.findByText('无权核实')).toBeVisible();
    fireEvent.click(detail.getByText('编辑员工'));
    await screen.findByDisplayValue('alice@example.test');
    expect(screen.queryByText('所属部门')).toBeNull();
    expect(identity.getEmployeeDepartments).toHaveBeenCalledOnce();
    fireEvent.click(
      within(screen.getByRole('dialog')).getByRole('button', {
        name: /确\s*认/,
      }),
    );
    await waitFor(() => expect(identity.updateUser).toHaveBeenCalledOnce());
    expect(vi.mocked(identity.updateUser).mock.calls[0][1]).not.toHaveProperty(
      'organizationUnitIds',
    );
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('员工范围变化后中止旧查询，迟到的结果不能覆盖新名单', async () => {
    let resolve!: (
      result: PagedResult<identity.IdentityUserGridRowDto>,
    ) => void;
    query.mockImplementationOnce(
      () =>
        new Promise((done) => {
          resolve = done;
        }),
    );
    const view = renderPage();
    await waitFor(() => expect(query).toHaveBeenCalledOnce());
    const previous = query.mock.calls[0][1];
    const old = row;
    viewer.initialState.dataScopeVersion = 'self';
    row = { ...row, id: 'u-admin', nickname: '本人' };
    view.rerender(
      <AntdApp>
        <Page />
      </AntdApp>,
    );
    await screen.findByText('本人');
    expect(previous.aborted).toBe(true);
    await act(async () => resolve({ items: [old], totalCount: 1 }));
    expect(screen.queryByText('alice')).toBeNull();
    expect(screen.getByText('本人')).toBeVisible();
  });

  it('登录与安全集中显示敏感操作，全部下线确认绑定当前员工，取消不发请求', async () => {
    access.canManageSessions = access.canRevokeSessions = true;
    menuPaths.add('/administration/identity/sessions');
    render(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <AntdApp>
          <Page />
        </AntdApp>
      </ConfigProvider>,
    );
    fireEvent.click((await cell()).getByText('登录与安全'));
    const panel = within(await screen.findByRole('dialog'));
    for (const name of ['要求改密', '重置密码', '禁用双因素'])
      expect(panel.getByText(name)).toBeVisible();
    const trigger = panel.getByText('全部下线');
    fireEvent.click(trigger);
    const confirm = await screen.findByRole('button', { name: '确认全部下线' });
    expect(confirm.closest('[role="dialog"]')).toHaveTextContent(
      /让「.*alice.*」的全部会话下线/,
    );
    fireEvent.click(
      within(confirm.closest('[role="dialog"]') as HTMLElement).getByRole(
        'button',
        { name: /取\s*消/ },
      ),
    );
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: '确认全部下线' })).toBeNull(),
    );
    expect(revokeAllSessionsByUser).not.toHaveBeenCalled();
    fireEvent.click(trigger);
    fireEvent.click(
      await screen.findByRole('button', { name: '确认全部下线' }),
    );
    await waitFor(() =>
      expect(revokeAllSessionsByUser).toHaveBeenCalledExactlyOnceWith(row.id),
    );
  });

  it('在员工行查看登录记录，按需查询且清空搜索不会扩大员工范围，撤权后关闭', async () => {
    access.canManageSessions = true;
    access.canManageSecurityLogs = true;
    access.canRevokeSessions = true;
    menuPaths.add('/administration/identity/sessions');
    menuPaths.add('/administration/identity/security-logs');
    const view = await loaded();
    expect(querySessions).not.toHaveBeenCalled();
    fireEvent.click((await cell()).getByText('登录与安全'));
    const drawer = within(await screen.findByRole('dialog'));
    const filters = [
      {
        field: 'userId',
        join: 'and',
        conditions: [{ op: 'eq', value: row.id }],
      },
    ];
    await waitFor(() =>
      expect(vi.mocked(querySessions).mock.lastCall?.[0].filters).toEqual(
        filters,
      ),
    );
    expect(drawer.queryByText('按用户吊销全部')).toBeNull();
    expect(querySecurityLogs).not.toHaveBeenCalled();
    const text = drawer.getByLabelText('搜索在线会话');
    fireEvent.change(text, { target: { value: 'Edge' } });
    fireEvent.keyDown(text, { key: 'Enter', keyCode: 13 });
    await waitFor(() =>
      expect(vi.mocked(querySessions).mock.lastCall?.[0]).toMatchObject({
        keyword: 'Edge',
        filters,
      }),
    );
    fireEvent.click(drawer.getByText('清空筛选'));
    await waitFor(() =>
      expect(
        vi.mocked(querySessions).mock.lastCall?.[0].keyword,
      ).toBeUndefined(),
    );
    expect(vi.mocked(querySessions).mock.lastCall?.[0].filters).toEqual(
      filters,
    );
    fireEvent.click(drawer.getByRole('tab', { name: '登录安全日志' }));
    await waitFor(() =>
      expect(vi.mocked(querySecurityLogs).mock.lastCall?.[0].filters).toEqual([
        {
          field: 'userName',
          join: 'and',
          conditions: [{ op: 'eq', value: row.userName }],
        },
      ]),
    );
    access.canManageSecurityLogs = false;
    view.rerender(
      <AntdApp>
        <Page />
      </AntdApp>,
    );
    await screen.findByText('alice');
    expect(screen.queryByRole('dialog')).toBeNull();
    fireEvent.click((await cell()).getByText('登录与安全'));
    const limited = within(await screen.findByRole('dialog'));
    await limited.findByLabelText('搜索在线会话');
    expect(limited.queryByText('登录安全日志')).toBeNull();
    expect(querySecurityLogs).toHaveBeenCalledTimes(1);
  });

  it('有会话权限但套餐未开放该页时不提供入口，也不预取数据', async () => {
    access.canManageSessions = true;
    access.canUpdateUsers = false;
    menuPaths.add('/administration/identity/security-logs');
    await loaded();
    fireEvent.click((await cell()).getByText('更多'));
    await screen.findByText('额外权限');
    expect(screen.queryByText('登录与安全')).toBeNull();
    expect(querySessions).not.toHaveBeenCalled();
    expect(querySecurityLogs).not.toHaveBeenCalled();
  });

  it('先点击创建时间再点击姓名，服务端遵守列优先级，改条件立刻暂停旧导出', async () => {
    await loaded();
    fireEvent.click(screen.getByRole('columnheader', { name: /创建时间/ }));
    await waitFor(() => expect(last()?.sort[0]?.field).toBe('creationTime'));
    fireEvent.click(screen.getByRole('columnheader', { name: /姓名/ }));
    await waitFor(() =>
      expect(last()?.sort).toEqual([
        { field: 'name', direction: 'asc' },
        { field: 'creationTime', direction: 'asc' },
      ]),
    );
    const button = screen.getByRole('button', { name: /导\s*出$/ });
    expect(button).toBeEnabled();
    const text = screen.getByLabelText('搜索员工');
    fireEvent.change(text, { target: { value: 'alice' } });
    expect(button).toBeEnabled();
    fireEvent.keyDown(text, { key: 'Enter', keyCode: 13 });
    expect(button).toBeDisabled();
    await waitFor(() => expect(last()?.keyword).toBe('alice'));
    await waitFor(() => expect(button).toBeEnabled());
  });

  it('账号状态用枚举多选提交同一字段的并集，清空后恢复列表', async () => {
    await loaded();
    await openFilters();
    await choose('账号状态', '启用');
    fireEvent.click(
      screen.getByText('已冻结', {
        selector: '.ant-select-item-option-content',
      }),
    );
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() =>
      expect(last()?.filters).toEqual([
        {
          field: 'status',
          join: 'or',
          conditions: [
            { op: 'eq', value: 'active' },
            { op: 'eq', value: 'locked' },
          ],
        },
      ]),
    );
    fireEvent.click(screen.getByText('清空筛选'));
    await waitFor(() => expect(last()?.filters).toEqual([]));
  });

  it('把页码、多列筛选和排序一并发给后端，并保留服务端返回的总数和双因素状态', async () => {
    await loaded();
    await openFilters();
    await choose('昵称匹配方式', '开头是');
    fireEvent.change(screen.getByLabelText('昵称'), {
      target: { value: 'ali' },
    });
    await choose('账号状态', '启用');
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() => expect(last()?.filters).toHaveLength(2));
    fireEvent.click(screen.getByRole('columnheader', { name: /创建时间/ }));
    await waitFor(() => expect(last()?.sort[0]?.field).toBe('creationTime'));
    fireEvent.click(screen.getByRole('columnheader', { name: /创建时间/ }));
    await waitFor(() => expect(last()?.sort[0]?.direction).toBe('desc'));
    expect(screen.getByTitle('7')).toBeInTheDocument();
    fireEvent.click(screen.getByText('3'));
    await waitFor(() => expect(last()?.skipCount).toBe(40));
    expect(identity.queryIdentityUsers).toHaveBeenCalledWith(
      {
        skipCount: 40,
        maxResultCount: 20,
        filters: [
          {
            field: 'nickname',
            join: 'and',
            conditions: [{ op: 'startsWith', value: 'ali' }],
          },
          {
            field: 'status',
            join: 'and',
            conditions: [{ op: 'eq', value: 'active' }],
          },
        ],
        sort: [{ field: 'creationTime', direction: 'desc' }],
      },
      expect.any(AbortSignal),
    );

    await enable('双因素');
    expect(heading('双因素')).toBeInTheDocument();
    expect(identity.getAssignableRoles).toHaveBeenCalled();
    expect(identity.getTwoFactorStatuses).not.toHaveBeenCalled();
  });

  it('保留高级列、创建和导出入口', async () => {
    await loaded();
    expect(
      screen.getByRole('button', { name: /新建员工/ }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: /导\s*出$/ }),
    ).toBeInTheDocument();
    expect(screen.queryByText('导入')).not.toBeInTheDocument();

    for (const label of ['邮箱已确认', '冻结', '双因素', '失败次数'])
      expect(heading(label)).toBeNull();
  });
  it('列设置按账号保存，仅当前用户下次打开仍显示已选列', async () => {
    const page = await loaded();
    await enable('失败次数');
    expect(heading('失败次数')).toBeInTheDocument();
    page.unmount();
    const remembered = await loaded();
    expect(heading('失败次数')).toBeInTheDocument();
    remembered.unmount();
    viewer.initialState.currentUser.userid = 'another-user';
    await loaded();
    expect(heading('失败次数')).toBeNull();
  });
  it('员工工具栏保留列设置和导出，导出按生效的组合条件和多列排序', async () => {
    vi.mocked(identity.exportIdentityUserQuery).mockResolvedValue({
      isQueued: true,
      message: '已排队',
    });

    await loaded();
    await enable('冻结');
    await openFilters();
    fireEvent.change(screen.getByRole('textbox', { name: '姓名' }), {
      target: { value: 'li' },
    });
    await choose('冻结', '否');
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() => expect(last()?.filters).toHaveLength(2));
    fireEvent.click(screen.getByRole('columnheader', { name: /姓名/ }));
    await waitFor(() => expect(last()?.sort[0]?.field).toBe('name'));
    fireEvent.click(screen.getByRole('columnheader', { name: /创建时间/ }));
    await waitFor(() => expect(last()?.sort).toHaveLength(2));
    fireEvent.click(screen.getByRole('columnheader', { name: /创建时间/ }));
    await waitFor(() => expect(last()?.sort[1]?.direction).toBe('desc'));
    const search = screen.getByLabelText('搜索员工');
    fireEvent.change(search, { target: { value: '  alice  ' } });
    fireEvent.keyDown(search, { key: 'Enter', keyCode: 13 });

    await waitFor(() => expect(last()?.keyword).toBe('alice'));
    fireEvent.change(search, { target: { value: '未提交的新词' } });

    fireEvent.click(screen.getByRole('button', { name: /导\s*出$/ }));
    await waitFor(() =>
      expect(identity.exportIdentityUserQuery).toHaveBeenCalledWith(
        expect.objectContaining({
          keyword: 'alice',
          skipCount: 0,
          filters: [
            {
              field: 'name',
              join: 'and',
              conditions: [{ op: 'contains', value: 'li' }],
            },
            {
              field: 'isLocked',
              join: 'and',
              conditions: [{ op: 'eq', value: 'false' }],
            },
          ],
          sort: [
            { field: 'name', direction: 'asc' },
            { field: 'creationTime', direction: 'desc' },
          ],
        }),
      ),
    );
    expect(screen.queryByRole('button', { name: /刷\s*新/ })).toBeNull();
    expect(screen.getByLabelText('列设置')).toBeVisible();
  });
  it('后台导出复用已生效条件，历史文件按需加载，撤权后提示重新导出', async () => {
    vi.mocked(identity.exportIdentityUserQuery).mockResolvedValue({
      isQueued: true,
    });
    const file = {
      id: 'file',
      fileName: 'users-2026.xlsx',
      creationTime: '2026-03-01T11:33:00Z',
    };
    vi.mocked(identity.getUserExportFiles).mockResolvedValue([file]);
    vi.mocked(identity.downloadExportFile).mockRejectedValueOnce({
      response: { status: 403 },
    });
    render(
      <QueryClientProvider client={new QueryClient()}>
        <AntdApp>
          <Page />
        </AntdApp>
      </QueryClientProvider>,
    );
    await screen.findByText('alice');
    const search = screen.getByLabelText('搜索员工');
    fireEvent.change(search, { target: { value: 'alice' } });
    fireEvent.keyDown(search, { key: 'Enter', keyCode: 13 });
    await waitFor(() => expect(last()?.keyword).toBe('alice'));
    const more = screen.getByRole('button', { name: '导出选项' });
    fireEvent.click(more);
    fireEvent.click(await screen.findByText('后台导出'));
    await screen.findByText(/导出任务已排队/);
    expect(identity.exportIdentityUserQuery).toHaveBeenCalledExactlyOnceWith(
      last(),
      true,
    );
    expect(identity.getUserExportFiles).not.toHaveBeenCalled();
    fireEvent.click(more);
    fireEvent.click(await screen.findByText('历史导出'));
    const list = within(await screen.findByRole('dialog'));
    await list.findByText(file.fileName);
    fireEvent.click(list.getByRole('button', { name: /下\s*载/ }));
    await screen.findByText(/当前权限或员工范围不允许下载/);
    expect(identity.downloadExportFile).toHaveBeenCalledExactlyOnceWith(
      file,
      expect.any(AbortSignal),
    );
  });

  it('额外权限与账号操作在更多菜单，确认后才删除', async () => {
    render(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <AntdApp>
          <Page />
        </AntdApp>
      </ConfigProvider>,
    );
    const actions = await cell();
    expect(actions.getByText('编辑')).toBeInTheDocument();
    expect(actions.getByText('登录与安全')).toBeInTheDocument();
    expect(actions.queryByText('重置密码')).toBeNull();
    expect(actions.queryByText('额外权限')).not.toBeInTheDocument();
    fireEvent.click(actions.getByText('更多'));
    expect(await screen.findByText('额外权限')).toBeInTheDocument();
    expect(screen.getByText('通常通过角色授权')).toBeInTheDocument();
    expect(screen.getByText('危险操作')).toBeInTheDocument();
    expect(screen.queryByText('禁用双因素')).toBeNull();
    fireEvent.click(screen.getByText('删除用户'));
    const confirm = await screen.findByRole('dialog');
    expect(confirm).toHaveTextContent('确认删除该用户？');
    row = { ...row, canDelete: false };
    act(refreshEmployeeDirectory);
    await waitFor(() => expect(query).toHaveBeenCalledTimes(2));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(identity.deleteUser).not.toHaveBeenCalled();
  });

  it('当前账号没有删除、模拟登录和切换双因素入口', async () => {
    row = { ...row, id: 'u-admin' };
    access.canImpersonateUsers = true;
    renderPage();
    fireEvent.click((await cell()).getByText('更多'));
    expect(await screen.findByText('额外权限')).toBeInTheDocument();
    expect(screen.queryByText('删除用户')).toBeNull();
    expect(screen.queryByText('模拟此用户')).toBeNull();
    fireEvent.click((await cell()).getByText('登录与安全'));
    await screen.findByRole('dialog');
    for (const label of ['禁用双因素', '要求改密', '冻结']) {
      expect(screen.queryByText(label)).not.toBeInTheDocument();
    }
  });

  it('确认时权限已过期但通知尚未到达，提示核对并按当前权限重查名单', async () => {
    vi.mocked(identity.deleteUser).mockRejectedValueOnce({
      response: { status: 404 },
    });
    render(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <AntdApp>
          <Page />
        </AntdApp>
      </ConfigProvider>,
    );
    fireEvent.click((await cell()).getByText('更多'));
    fireEvent.click(await screen.findByText('删除用户'));
    const confirm = within(await screen.findByRole('dialog'));
    row = { ...row, canDelete: false, canManagePermissions: false };
    fireEvent.click(confirm.getByRole('button', { name: 'OK' }));
    await screen.findByText('员工不存在或已超出管理范围，请核对最新名单。');
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await waitFor(() => expect(query).toHaveBeenCalledTimes(2));
    expect(identity.deleteUser).toHaveBeenCalledExactlyOnceWith(row.id);
    expect((await cell()).queryByText('更多')).toBeNull();
    expect(screen.queryByText('已删除')).toBeNull();
  });

  it('收回额外授权后关闭编辑器，恢复权限不会恢复旧草稿', async () => {
    access.canManageUserRoles = false;
    const view = renderPage();
    fireEvent.click((await cell()).getByText('更多'));
    fireEvent.click(await screen.findByText('额外权限'));
    expect(screen.getByText('额外权限编辑器')).toBeVisible();
    access.canManageUserPermissions = false;
    view.rerender(
      <AntdApp>
        <Page />
      </AntdApp>,
    );
    expect(screen.queryByText('额外权限编辑器')).toBeNull();
    fireEvent.click((await cell()).getByText('更多'));
    expect(await screen.findByText('删除用户')).toBeInTheDocument();
    expect(screen.queryByText('额外权限')).toBeNull();
    access.canManageUserPermissions = true;
    view.rerender(
      <AntdApp>
        <Page />
      </AntdApp>,
    );
    expect(screen.queryByText('额外权限编辑器')).toBeNull();
  });

  it('失去删除权时收起确认框，失去用户列表权限时卸载表格', async () => {
    const view = renderPage();
    fireEvent.click((await cell()).getByText('更多'));
    fireEvent.click(await screen.findByText('删除用户'));
    expect(await screen.findByRole('dialog')).toHaveTextContent('删除该用户');
    access.canDeleteUsers = false;
    view.rerender(
      <AntdApp>
        <Page />
      </AntdApp>,
    );
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(identity.deleteUser).not.toHaveBeenCalled();
    access.canManageUsers = false;
    view.rerender(
      <AntdApp>
        <Page />
      </AntdApp>,
    );
    expect(screen.queryByText('alice')).toBeNull();
    expect(screen.queryByText('新建员工')).toBeNull();
  });

  it('只读角色保留列表，不能用敏感字段排序或筛选，也不读取角色和双因素管理端点', async () => {
    access = {};
    row = { ...row, twoFactorEnabled: null };
    renderPage();

    await screen.findByText('alice');
    expect(heading('操作')).toBeNull();
    expect(
      screen.queryByRole('button', { name: /新建员工|导\s*出/ }),
    ).not.toBeInTheDocument();

    await enable('手机号');
    for (const name of ['邮箱', '手机号']) {
      expect(heading(name)).toBeInTheDocument();
      expect(heading(name)).not.toHaveAttribute('aria-sort');
      expect(
        heading(name)?.querySelector('.ant-table-column-sorters'),
      ).toBeNull();
    }
    await openFilters();
    for (const name of [
      '邮箱',
      '手机号',
      '双因素',
      '邮箱已确认',
      '冻结',
      '失败次数',
    ])
      expect(
        within(screen.getByRole('dialog')).queryByLabelText(name),
      ).toBeNull();
    await choose('账号状态', '停用');
    expect(screen.queryByText('已冻结')).toBeNull();
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() =>
      expect(last()?.filters[0]?.conditions[0]?.value).toBe('inactive'),
    );
    expect(identity.getAssignableRoles).not.toHaveBeenCalled();
    expect(identity.getTwoFactorStatuses).not.toHaveBeenCalled();
  });
});
