import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App as AntdApp, ConfigProvider } from 'antd';
import { useState } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { refreshEmployeeDirectory } from '@/hooks/useEmployeeDirectoryRefresh';
import OrganizationUnitsPage from './index';

const mocks = vi.hoisted(() => ({
  useAccess: vi.fn(),
  getAllRoles: vi.fn(),
  link: vi.fn(),
  searchUserOptions: vi.fn(),
  getOrganizationUnits: vi.fn(),
  getOrganizationUnitMembers: vi.fn(),
  getOrganizationUnitRoles: vi.fn(),
  createOrganizationUnit: vi.fn(),
  updateOrganizationUnit: vi.fn(),
  deleteOrganizationUnit: vi.fn(),
  moveOrganizationUnit: vi.fn(),
  addOrganizationUnitMembers: vi.fn(),
  removeOrganizationUnitMember: vi.fn(),
  addOrganizationUnitRoles: vi.fn(),
  removeOrganizationUnitRole: vi.fn(),
}));

vi.mock('@/abp/gridQuery', () => ({
  postGridQuery: (url: string, grid: unknown, signal: AbortSignal) =>
    url.endsWith('/query-members')
      ? mocks.getOrganizationUnitMembers(url, grid, signal)
      : mocks.getOrganizationUnitRoles(url, grid, signal),
}));
vi.mock('@umijs/max', () => ({
  useSearchParams: () => {
    const [params, setParams] = useState<Record<string, string>>({});
    return [new URLSearchParams(mocks.link() ?? params), setParams];
  },
  useAccess: () => ({
    canManageOrganizationUnits: true,
    canManageUsers: true,
    ...mocks.useAccess(),
  }),
}));
vi.mock('@/abp/identityAdmin', async (actual) => ({
  ...(await actual<typeof import('@/abp/identityAdmin')>()),
  ...mocks,
}));
vi.mock('@/abp/identity', () => ({
  getAllRoles: mocks.getAllRoles,
  searchUserOptions: mocks.searchUserOptions,
}));

const permissions = {
  canCreateOrganizationUnits: true,
  canUpdateOrganizationUnits: true,
  canDeleteOrganizationUnits: true,
  canManageOrganizationUnitMembers: true,
  canManageOrganizationUnitRoles: true,
};

const units = [
  { id: 'root-1', parentId: null, displayName: '研发部', code: '00001' },
  { id: 'root-2', parentId: null, displayName: '财务部', code: '00002' },
];

const knownId = '6d07b1ca-a17f-4936-89ac-b4edaffcea4c';
const secondId = 'fc0e1663-e36b-479a-8d13-e6725b283a2c';

function renderPage() {
  return render(
    <AntdApp>
      <OrganizationUnitsPage />
    </AntdApp>,
  );
}

async function selectDepartment() {
  fireEvent.click(await screen.findByText('研发部'));
  await waitFor(() =>
    expect(mocks.getOrganizationUnitMembers).toHaveBeenCalledWith(
      '/api/app/organization-unit/root-1/query-members',
      expect.objectContaining({ skipCount: 0, maxResultCount: 10 }),
      expect.any(AbortSignal),
    ),
  );
}

describe('部门维护', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.link.mockReset();
    mocks.useAccess.mockReturnValue(permissions);
    mocks.getOrganizationUnits.mockResolvedValue(units);
    mocks.getOrganizationUnitMembers.mockResolvedValue({
      items: [
        {
          id: 'user-1',
          userName: 'alice',
          email: 'alice@example.test',
          canManageDepartments: true,
        },
      ],
      totalCount: 1,
    });
    mocks.getOrganizationUnitRoles.mockResolvedValue({
      items: [{ id: 'role-1', name: '业务查看' }],
    });
    mocks.createOrganizationUnit.mockResolvedValue({ id: 'new-department' });
    mocks.searchUserOptions.mockResolvedValue({
      items: [
        { id: knownId, userName: '照常选择用户', canManageDepartments: true },
        {
          id: secondId,
          userName: '只能查询的员工',
          canManageDepartments: false,
        },
      ],
    });
    mocks.getAllRoles.mockResolvedValue({
      items: [{ id: knownId, name: '照常选择角色' }],
    });
  });

  it.each([
    ['新建根部门', { displayName: '新部门' }],
    ['添加子部门', { displayName: '新部门', parentId: 'root-1' }],
  ])('已选中部门时，%s仍使用明确的父级', async (buttonName, payload) => {
    renderPage();
    await selectDepartment();
    fireEvent.click(screen.getByRole('button', { name: buttonName }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('部门名称'), {
      target: { value: '新部门' },
    });
    const form = dialog.querySelector('form');
    expect(form).toBeTruthy();
    if (form) fireEvent.submit(form);
    await waitFor(() =>
      expect(mocks.createOrganizationUnit).toHaveBeenCalledWith(payload),
    );
  });

  it('部门目录加载失败可重试，保留联查目标并响应同页切换', async () => {
    mocks.link.mockReturnValue({ departmentId: 'root-1' });
    mocks.getOrganizationUnits.mockRejectedValueOnce(new Error('offline'));
    const view = renderPage();
    await screen.findByText('部门加载失败');
    expect(screen.queryByText('暂无部门')).toBeNull();
    expect(mocks.getOrganizationUnitMembers).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    const current = () => mocks.getOrganizationUnitMembers.mock.lastCall?.[0];
    await waitFor(() =>
      expect(current()).toBe('/api/app/organization-unit/root-1/query-members'),
    );
    mocks.link.mockReturnValue({ departmentId: 'root-2' });
    view.rerender(
      <AntdApp>
        <OrganizationUnitsPage />
      </AntdApp>,
    );
    await waitFor(() =>
      expect(current()).toBe('/api/app/organization-unit/root-2/query-members'),
    );
  });

  it('切换部门取消旧请求，先前部门迟到的响应不覆盖当前成员', async () => {
    let release = () => {};
    mocks.getOrganizationUnitMembers.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          release = () =>
            resolve({
              items: [{ id: 'old', nickname: '原部门成员' }],
              totalCount: 1,
            });
        }),
    );
    renderPage();
    await selectDepartment();
    const signal = mocks.getOrganizationUnitMembers.mock.calls[0][2];
    fireEvent.click(screen.getByText('财务部'));
    await screen.findByText('alice');
    expect(signal.aborted).toBe(true);
    await act(async () => release());
    expect(screen.queryByText('原部门成员')).toBeNull();
    expect(screen.getByText('alice')).toBeInTheDocument();
  });

  it('在同一部门仅可移除授权范围内的成员，筛选后调岗撤权同步收回入口', async () => {
    const managed = {
      id: 'user-1',
      userName: 'alice',
      canManageDepartments: true,
    };
    const readonly = {
      id: 'user-2',
      userName: 'alex',
      canManageDepartments: false,
    };
    mocks.getOrganizationUnitMembers.mockResolvedValue({
      items: [managed, readonly],
      totalCount: 2,
    });
    renderPage();
    await selectDepartment();
    const row = async (name: string) =>
      within(
        (await screen.findByText(name)).closest('tr') as HTMLTableRowElement,
      );
    expect((await row('alice')).getByText('移除')).toBeVisible();
    expect((await row('alex')).queryByText('移除')).toBeNull();
    const search = screen.getByLabelText('搜索部门成员');
    fireEvent.change(search, { target: { value: 'al' } });
    fireEvent.keyDown(search, { key: 'Enter', keyCode: 13 });
    await waitFor(() =>
      expect(mocks.getOrganizationUnitMembers.mock.lastCall?.[1].keyword).toBe(
        'al',
      ),
    );
    mocks.getOrganizationUnitMembers.mockResolvedValue({
      items: [{ ...managed, canManageDepartments: false }, readonly],
      totalCount: 2,
    });
    act(refreshEmployeeDirectory);
    await waitFor(() => expect(screen.queryByText('移除')).toBeNull());
    expect(mocks.getOrganizationUnitMembers.mock.lastCall?.[1].keyword).toBe(
      'al',
    );
    expect(screen.getByText('alice')).toBeVisible();
    expect(mocks.removeOrganizationUnitMember).not.toHaveBeenCalled();
  });

  it('换到财务部时不会把研发部的邮箱筛选带到新部门', async () => {
    mocks.useAccess.mockReturnValue({
      ...permissions,
      canViewEmployeeContact: true,
    });
    renderPage();
    await selectDepartment();
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    fireEvent.change(await screen.findByLabelText('邮箱'), {
      target: { value: 'alice' },
    });
    fireEvent.click(screen.getByText('应用筛选'));
    const last = () => mocks.getOrganizationUnitMembers.mock.lastCall;
    await waitFor(() => expect(last()?.[1].filters[0]?.field).toBe('email'));
    fireEvent.click(screen.getByText('财务部'));
    await waitFor(() =>
      expect(last()?.[0]).toBe(
        '/api/app/organization-unit/root-2/query-members',
      ),
    );
    expect(last()?.[1].filters).toEqual([]);
  });

  it('失去联系方式权限后即使仍可编辑员工也不沿用邮箱条件和排序', async () => {
    mocks.useAccess.mockReturnValue({
      ...permissions,
      canViewEmployeeContact: true,
    });
    const view = renderPage();
    await selectDepartment();
    fireEvent.click(await screen.findByRole('columnheader', { name: /邮箱/ }));
    await waitFor(() =>
      expect(
        mocks.getOrganizationUnitMembers.mock.lastCall?.[1].sort[0]?.field,
      ).toBe('email'),
    );
    fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
    fireEvent.change(await screen.findByLabelText('邮箱'), {
      target: { value: 'alice' },
    });
    fireEvent.click(screen.getByText('应用筛选'));
    await waitFor(() =>
      expect(
        mocks.getOrganizationUnitMembers.mock.lastCall?.[1].filters[0]?.field,
      ).toBe('email'),
    );
    mocks.useAccess.mockReturnValue({ ...permissions, canUpdateUsers: true });
    mocks.getOrganizationUnitMembers.mockClear().mockResolvedValue({
      items: [{ id: 'user-2', nickname: '仅昵称' }],
      totalCount: 1,
    });
    view.rerender(
      <AntdApp>
        <OrganizationUnitsPage />
      </AntdApp>,
    );
    await selectDepartment();
    await screen.findByText('仅昵称');
    expect(screen.queryByText('alice@example.test')).toBeNull();
    expect(mocks.getOrganizationUnitMembers.mock.lastCall?.[1]).toMatchObject({
      filters: [],
      sort: [],
    });
  });

  it('以成员为主，部门统一角色默认折叠并按需读取', async () => {
    renderPage();
    await selectDepartment();
    expect(await screen.findByText('alice')).toBeTruthy();
    expect(screen.queryAllByRole('tab')).toHaveLength(0);
    expect(mocks.getOrganizationUnitRoles).not.toHaveBeenCalled();

    fireEvent.click(screen.getByText('统一角色（可选）'));
    expect(await screen.findByText('业务查看')).toBeTruthy();
    expect(mocks.getOrganizationUnitRoles).toHaveBeenCalledWith(
      '/api/app/organization-unit/root-1/query-roles',
      expect.anything(),
      expect.any(AbortSignal),
    );
    expect(screen.getByText('本部门所有成员自动获得这些角色。')).toBeTruthy();
  });

  it('只读权限仍可查看成员和统一角色，不显示写入操作', async () => {
    mocks.useAccess.mockReturnValue(
      Object.fromEntries(Object.keys(permissions).map((key) => [key, false])),
    );
    renderPage();
    await selectDepartment();
    expect(await screen.findByText('alice')).toBeTruthy();
    fireEvent.click(screen.getByText('统一角色（可选）'));
    expect(await screen.findByText('业务查看')).toBeTruthy();

    for (const name of [
      '新建根部门',
      '添加子部门',
      '重命名',
      '移动部门',
      '删除部门',
      '添加成员',
      '添加角色',
    ]) {
      expect(screen.queryByRole('button', { name })).toBeNull();
    }
    expect(screen.queryByRole('button', { name: /更\s*多/ })).toBeNull();
    expect(screen.queryByText('移除')).toBeNull();
  });

  it('部门管理收进更多，重命名仍回填并更新当前部门', async () => {
    renderPage();
    await selectDepartment();
    for (const name of ['重命名', '移动部门', '删除部门']) {
      expect(screen.queryByRole('button', { name })).toBeNull();
    }
    expect(screen.getByRole('button', { name: '添加成员' })).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /更\s*多/ }));
    fireEvent.click(await screen.findByRole('menuitem', { name: '重命名' }));
    const dialog = await screen.findByRole('dialog');
    const name = within(dialog).getByLabelText('部门名称');
    expect(name).toHaveValue('研发部');
    fireEvent.change(name, { target: { value: '技术部' } });
    const form = dialog.querySelector('form');
    if (form) fireEvent.submit(form);
    await waitFor(() =>
      expect(mocks.updateOrganizationUnit).toHaveBeenCalledWith('root-1', {
        displayName: '技术部',
      }),
    );
  });

  it('移动部门只提供当前子树以外的目标，子孙可在跨层选择时被排除', async () => {
    mocks.getOrganizationUnits.mockResolvedValue([
      ...units,
      {
        id: 'child',
        parentId: 'root-1',
        displayName: '平台组',
        code: '00001.1',
      },
      {
        id: 'grandchild',
        parentId: 'child',
        displayName: '客户端',
        code: '00001.1.1',
      },
      {
        id: 'other',
        parentId: 'root-2',
        displayName: '会计组',
        code: '00002.1',
      },
    ]);
    renderPage();
    await selectDepartment();
    fireEvent.click(screen.getByRole('button', { name: /更\s*多/ }));
    fireEvent.click(await screen.findByRole('menuitem', { name: '移动部门' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.mouseDown(within(dialog).getByRole('combobox'));
    await waitFor(() => expect(screen.getAllByText('会计组')).toHaveLength(2));
    expect(screen.getAllByText('平台组')).toHaveLength(1);
    expect(screen.getAllByText('客户端')).toHaveLength(1);
  });

  it('撤销部门操作后保留可读列表并收起未提交的确认', async () => {
    const view = renderPage();
    await selectDepartment();
    fireEvent.click(screen.getByRole('button', { name: /更\s*多/ }));
    fireEvent.click(await screen.findByRole('menuitem', { name: '删除部门' }));
    expect(await screen.findByRole('dialog')).toHaveTextContent('删除部门');
    mocks.useAccess.mockReturnValue({});
    view.rerender(
      <AntdApp>
        <OrganizationUnitsPage />
      </AntdApp>,
    );
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(screen.queryByRole('button', { name: /更\s*多/ })).toBeNull();
    expect(screen.queryByText('添加成员')).toBeNull();
    expect(screen.getByText('alice')).toBeVisible();
    expect(mocks.deleteOrganizationUnit).not.toHaveBeenCalled();
    mocks.useAccess.mockReturnValue({
      ...permissions,
      canManageOrganizationUnits: false,
    });
    view.rerender(
      <AntdApp>
        <OrganizationUnitsPage />
      </AntdApp>,
    );
    expect(screen.queryByText('添加子部门')).toBeNull();
    expect(screen.queryByText('alice')).toBeNull();
  });

  it('仅有删除权限时更多只提供删除，确认前不执行', async () => {
    mocks.useAccess.mockReturnValue({ canDeleteOrganizationUnits: true });
    renderPage();
    await selectDepartment();
    fireEvent.click(screen.getByRole('button', { name: /更\s*多/ }));
    expect(screen.queryByRole('menuitem', { name: '重命名' })).toBeNull();
    expect(screen.queryByRole('menuitem', { name: '移动部门' })).toBeNull();
    fireEvent.click(await screen.findByRole('menuitem', { name: '删除部门' }));
    const dialog = await screen.findByRole('dialog');
    expect(dialog).toHaveAccessibleName('确认删除部门「研发部」？');
    expect(mocks.deleteOrganizationUnit).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole('button', { name: '删 除' }));
    await waitFor(() =>
      expect(mocks.deleteOrganizationUnit).toHaveBeenCalledWith('root-1'),
    );
  });

  it('仅有部门权限时可用明确 ID 添加角色，不能查看或按 ID 添加成员', async () => {
    mocks.useAccess.mockReturnValue({
      ...permissions,
      canManageUsers: false,
    });
    renderPage();
    fireEvent.click(await screen.findByText('研发部'));
    await screen.findByText('查看和维护部门成员需要员工查询权限。');
    expect(screen.queryByText('添加成员')).toBeNull();
    expect(screen.queryByLabelText('搜索部门成员')).toBeNull();
    fireEvent.click(screen.getByText('统一角色（可选）'));
    fireEvent.click(await screen.findByRole('button', { name: '添加角色' }));
    const dialog = await screen.findByRole('dialog');
    const field = within(dialog).getByLabelText('角色 ID');
    const form = dialog.querySelector('form');
    if (!form) throw new Error('部门授权弹窗缺少表单');

    fireEvent.change(field, { target: { value: 'not-a-guid' } });
    expect(
      within(dialog).queryByText('请输入带连字符的完整角色 ID'),
    ).toBeNull();
    fireEvent.submit(form);
    expect(
      await within(dialog).findByText('请输入带连字符的完整角色 ID'),
    ).toBeTruthy();
    expect(mocks.addOrganizationUnitRoles).not.toHaveBeenCalled();

    fireEvent.change(field, {
      target: {
        value: `${knownId.toUpperCase()}，\n${secondId}\n${knownId}`,
      },
    });
    fireEvent.submit(form);
    await waitFor(() =>
      expect(mocks.addOrganizationUnitRoles).toHaveBeenCalledExactlyOnceWith(
        'root-1',
        [knownId, secondId],
      ),
    );
    expect(mocks.searchUserOptions).not.toHaveBeenCalled();
    expect(mocks.getOrganizationUnitMembers).not.toHaveBeenCalled();
    expect(mocks.addOrganizationUnitMembers).not.toHaveBeenCalled();
    expect(mocks.getAllRoles).not.toHaveBeenCalled();
  });

  it.each([
    ['添加成员', '用户', 'canManageUsers', 'searchUserOptions'],
    ['添加角色', '角色', 'canManageRoles', 'getAllRoles'],
  ] as const)(
    '同时持有目录读取权限时仍可用原选择器%s',
    async (button, label, permission, endpoint) => {
      mocks.useAccess.mockReturnValue({ ...permissions, [permission]: true });
      renderPage();
      await selectDepartment();
      if (button === '添加角色')
        fireEvent.click(screen.getByText('统一角色（可选）'));
      fireEvent.click(await screen.findByRole('button', { name: button }));
      const dialog = await screen.findByRole('dialog');
      expect(
        within(dialog).getByRole('combobox', { name: label }),
      ).toBeTruthy();
      await waitFor(() => expect(mocks[endpoint]).toHaveBeenCalled());
    },
  );

  it('提交的员工超出范围时保留弹窗并提示重新选择', async () => {
    mocks.useAccess.mockReturnValue({ canManageOrganizationUnitMembers: true });
    mocks.addOrganizationUnitMembers.mockRejectedValueOnce({
      response: { status: 404 },
    });
    render(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <AntdApp>
          <OrganizationUnitsPage />
        </AntdApp>
      </ConfigProvider>,
    );
    await selectDepartment();
    fireEvent.click(screen.getByRole('button', { name: '添加成员' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.mouseDown(within(dialog).getByRole('combobox', { name: '用户' }));
    await waitFor(() =>
      expect(within(dialog).getByText(/整批不会添加/)).toBeVisible(),
    );
    fireEvent.click(await screen.findByText(/只能查询的员工/));
    fireEvent.click(await screen.findByText(/照常选择用户/));
    const form = dialog.querySelector('form');
    if (!form) throw new Error('添加成员弹窗缺少表单');
    fireEvent.submit(form);
    expect(
      await screen.findByText('员工不存在或已超出管理范围，请重新选择。'),
    ).toBeTruthy();
    expect(mocks.addOrganizationUnitMembers).toHaveBeenCalledExactlyOnceWith(
      'root-1',
      [knownId],
    );
    expect(within(dialog).getByRole('combobox', { name: '用户' })).toBeTruthy();
  });
});
