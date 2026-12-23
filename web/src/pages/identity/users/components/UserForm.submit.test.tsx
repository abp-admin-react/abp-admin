import { act, render, screen, waitFor } from '@testing-library/react';
import { App, Form } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  createUserByNickname,
  getEmployeeDepartments,
  getUserDirectRoleNames,
  getUserEffectiveRoleNames,
  type IdentityUserDto,
  updateUser,
} from '@/abp/identity';

const harness = vi.hoisted(() => ({ form: vi.fn() }));
vi.mock('@/abp/identity', () => ({
  createUserByNickname: vi.fn(),
  getEmployeeDepartments: vi.fn(),
  getUserDirectRoleNames: vi.fn(),
  getUserEffectiveRoleNames: vi.fn(),
  updateUser: vi.fn(),
  resetUserPassword: vi.fn(),
}));
vi.mock('@ant-design/pro-components', () => ({
  ModalForm: (props: any) => {
    harness.form(props);
    return <Form>{props.children}</Form>;
  },
  ProFormText: Object.assign(({ label }: any) => <input aria-label={label} />, {
    Password: () => null,
  }),
  ProFormTreeSelect: ({ label, extra }: { label: string; extra?: string }) => (
    <>
      <select aria-label={label} />
      {extra && <p>{extra}</p>}
    </>
  ),
  ProFormSwitch: ({ label }: any) => (
    <input aria-label={label} type="checkbox" />
  ),
  ProFormSelect: ({ label, extra }: any) => (
    <>
      <select aria-label={label} />
      <p>{extra}</p>
    </>
  ),
}));

const record: IdentityUserDto = {
  id: 'u-1',
  userName: 'alice',
  email: 'alice@t.com',
  isActive: true,
  lockoutEnabled: true,
  concurrencyStamp: 'stamp',
};

describe('用户表单角色与更多选项', () => {
  beforeEach(() => vi.clearAllMocks());

  it('无角色管理权限不读取或回写角色，未展开更多选项保持原安全开关', async () => {
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="编辑用户"
          trigger={<a>编辑</a>}
          roles={[]}
          record={record}
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const form = harness.form.mock.calls[0][0];
    await act(async () => {
      await form.request();
    });
    await act(() =>
      form.onFinish({
        nickname: undefined,
        email: 'alice@t.com',
        roleNames: ['inherited-role'],
      }),
    );
    expect(getUserDirectRoleNames).not.toHaveBeenCalled();
    expect(screen.getByText('更多选项')).toBeTruthy();
    expect(screen.queryByText('高级安全选项')).toBeNull();
    expect(screen.queryByLabelText('直接角色')).toBeNull();
    expect(screen.queryByLabelText('所属部门')).toBeNull();
    expect(getEmployeeDepartments).not.toHaveBeenCalled();
    expect(updateUser).toHaveBeenCalledWith(
      'u-1',
      expect.objectContaining({
        userName: 'alice',
        isActive: true,
        lockoutEnabled: true,
      }),
      expect.any(Function),
    );
    expect(vi.mocked(updateUser).mock.calls[0][1]).not.toHaveProperty(
      'extraProperties',
    );
    expect(vi.mocked(updateUser).mock.calls[0][1]).not.toHaveProperty(
      'roleNames',
    );
  });

  it('资料编辑只种子直接角色，修改角色选择时才提交（不把部门角色固化）', async () => {
    vi.mocked(getUserDirectRoleNames).mockResolvedValue({
      items: ['direct-role'],
    });
    vi.mocked(getUserEffectiveRoleNames).mockResolvedValue(['ou-role']);
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="编辑用户"
          trigger={<a>编辑</a>}
          roles={[
            { id: 'direct-role', name: 'direct-role' },
            { id: 'ou-role', name: 'ou-role' },
          ]}
          record={record}
          canManageRoles
          canEditSecurity
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const form = harness.form.mock.calls[0][0];
    let seeded: { roleNames?: string[] } = {};
    await act(async () => {
      seeded = await form.request();
    });
    expect(seeded).toMatchObject({ roleNames: ['direct-role'] });
    expect(getUserDirectRoleNames).toHaveBeenCalledWith('u-1');
    await waitFor(() => {
      expect(screen.getByText(/ou-role.*由部门授予/)).toBeTruthy();
    });
    await act(() =>
      form.onFinish({
        nickname: undefined,
        email: 'alice@t.com',
        roleNames: ['direct-role'],
        isActive: false,
        lockoutEnabled: false,
      }),
    );
    expect(updateUser).toHaveBeenCalledWith(
      'u-1',
      expect.objectContaining({
        isActive: false,
        lockoutEnabled: false,
      }),
      expect.any(Function),
    );
    expect(vi.mocked(updateUser).mock.calls[0][1]).not.toHaveProperty(
      'extraProperties',
    );
    expect(vi.mocked(updateUser).mock.calls[0][1]).not.toHaveProperty(
      'roleNames',
    );
    await act(() =>
      form.onFinish({
        nickname: undefined,
        email: 'alice@t.com',
        roleNames: ['direct-role', 'ou-role'],
      }),
    );
    expect(updateUser).toHaveBeenLastCalledWith(
      'u-1',
      expect.not.objectContaining({ roleNames: expect.anything() }),
      expect.any(Function),
    );
    await act(() =>
      form.onFinish({
        nickname: undefined,
        email: 'alice@t.com',
        roleNames: ['direct-role', 'another-direct'],
      }),
    );
    expect(updateUser).toHaveBeenLastCalledWith(
      'u-1',
      expect.objectContaining({
        roleNames: ['direct-role', 'another-direct'],
      }),
      expect.any(Function),
    );
    await act(() =>
      form.onFinish({
        nickname: undefined,
        email: 'alice@t.com',
        roleNames: undefined,
      }),
    );
    expect(updateUser).toHaveBeenLastCalledWith(
      'u-1',
      expect.objectContaining({ roleNames: [] }),
      expect.any(Function),
    );
  });

  it('没有联系方式或安全信息权限时忽略伪造的表单值，空登录名用 ID 占位', async () => {
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="编辑员工"
          roles={[]}
          record={{ ...record, userName: '', email: 'a***@example.test' }}
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const form = harness.form.mock.calls[0][0];
    await act(() =>
      form.onFinish({
        email: 'wrong@example.test',
        phoneNumber: '13800000001',
        lockoutEnabled: false,
        name: '张伟',
      }),
    );
    expect(updateUser).toHaveBeenCalledExactlyOnceWith(
      'u-1',
      expect.objectContaining({
        userName: 'u-1',
        email: 'a***@example.test',
        lockoutEnabled: true,
        name: '张伟',
      }),
      expect.any(Function),
    );
    expect(vi.mocked(updateUser).mock.calls[0][1]).not.toHaveProperty(
      'phoneNumber',
    );
  });

  it('允许编辑联系方式时保留用户输入，不能改动隐藏的锁定开关', async () => {
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="编辑员工"
          roles={[]}
          canViewContact
          record={record}
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const form = harness.form.mock.calls[0][0];
    await act(() =>
      form.onFinish({
        email: 'new@example.test',
        phoneNumber: '13800000001',
        lockoutEnabled: false,
      }),
    );
    expect(updateUser).toHaveBeenCalledExactlyOnceWith(
      'u-1',
      expect.objectContaining({
        userName: 'alice',
        email: 'new@example.test',
        phoneNumber: '13800000001',
        lockoutEnabled: true,
      }),
      expect.any(Function),
    );
  });

  it('旧邮箱形式登录名保留原值，另存昵称', async () => {
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="编辑用户"
          roles={[]}
          record={{ ...record, userName: 'legacy@example.org' }}
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const form = harness.form.mock.calls[0][0];
    await act(async () =>
      expect((await form.request()).nickname).toBeUndefined(),
    );
    await act(() => form.onFinish({ nickname: ' 张伟 ', email: record.email }));
    expect(updateUser).toHaveBeenCalledWith(
      record.id,
      expect.objectContaining({
        userName: 'legacy@example.org',
        extraProperties: { Nickname: '张伟' },
        concurrencyStamp: record.concurrencyStamp,
      }),
      expect.any(Function),
    );
  });

  it('新建用户无角色管理权限时不提交隐藏的角色字段', async () => {
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="新建用户"
          trigger={<a>新建</a>}
          roles={[]}
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const form = harness.form.mock.calls[0][0];
    await act(async () => {
      expect(await form.request()).toMatchObject({
        isActive: true,
        lockoutEnabled: true,
      });
    });
    await act(() =>
      form.onFinish({
        nickname: '相同昵称',
        email: 'new@t.com',
        password: 'strong-pass',
        isActive: true,
        lockoutEnabled: true,
        roleNames: ['hidden'],
      }),
    );
    expect(createUserByNickname).toHaveBeenCalled();
    expect(vi.mocked(createUserByNickname).mock.calls[0][0]).not.toHaveProperty(
      'userName',
    );
    expect(vi.mocked(createUserByNickname).mock.calls[0][0]).not.toHaveProperty(
      'roleNames',
    );
  });

  it('调岗回传原部门与新部门，不把新部门角色存成直授，原有直授保留', async () => {
    vi.mocked(getEmployeeDepartments).mockResolvedValue([
      {
        id: 'ou-1',
        parentId: null,
        code: '01',
        displayName: '运营',
        roleNames: ['客服'],
        isMember: true,
      },
      {
        id: 'ou-2',
        parentId: null,
        code: '02',
        displayName: '研发',
        roleNames: ['质检', '查账'],
        isMember: false,
      },
    ]);
    vi.mocked(getUserDirectRoleNames).mockResolvedValue({ items: ['查账'] });
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="编辑员工"
          canManageDepartments
          canManageRoles
          roles={[]}
          record={record}
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const latest = () => harness.form.mock.lastCall?.[0];
    let initial:
      | { organizationUnitIds: string[]; roleNames: string[] }
      | undefined;
    await act(async () => {
      initial = await latest().request();
    });
    expect(initial).toMatchObject({
      organizationUnitIds: ['ou-1'],
      roleNames: ['查账'],
    });
    expect(getEmployeeDepartments).toHaveBeenCalledExactlyOnceWith(record.id);
    expect(getUserEffectiveRoleNames).not.toHaveBeenCalled();
    const change = {
      organizationUnitIds: ['ou-2'],
      roleNames: ['查账', '质检', '客服', '直接补充'],
    };
    expect(screen.getByText(/运营授予「客服」/)).toBeInTheDocument();
    act(() => latest().onValuesChange(change, change));
    expect(screen.getByText(/研发授予「质检、查账」/)).toBeInTheDocument();
    expect(screen.queryByText(/运营授予/)).toBeNull();
    await act(() => latest().onFinish({ ...change, email: record.email }));
    expect(updateUser).toHaveBeenCalledExactlyOnceWith(
      record.id,
      expect.objectContaining({
        roleNames: ['查账', '直接补充'],
        organizationUnitIds: ['ou-2'],
        expectedOrganizationUnitIds: ['ou-1'],
        concurrencyStamp: record.concurrencyStamp,
      }),
      expect.any(Function),
    );
  });

  it('新建时只传已选部门和补充的直接角色', async () => {
    vi.mocked(getEmployeeDepartments).mockResolvedValue([
      {
        id: 'ou-1',
        parentId: null,
        code: '01',
        displayName: '运营',
        roleNames: ['客服'],
        isMember: false,
      },
    ]);
    const { UserForm } = await import('./UserForms');
    render(
      <App>
        <UserForm
          title="新建员工"
          canManageDepartments
          canManageRoles
          roles={[]}
          onSuccess={vi.fn()}
        />
      </App>,
    );
    const latest = () => harness.form.mock.lastCall?.[0];
    await act(async () => {
      await latest().request();
    });
    const change = {
      organizationUnitIds: ['ou-1'],
      roleNames: ['客服', '只读'],
    };
    expect(screen.queryByText(/运营授予/)).toBeNull();
    act(() => latest().onValuesChange(change, change));
    expect(screen.getByText(/运营授予「客服」/)).toBeInTheDocument();
    await act(() =>
      latest().onFinish({
        ...change,
        nickname: '小周',
        email: 'test@example.test',
        password: 'Dummy.1',
      }),
    );
    expect(createUserByNickname).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({
        roleNames: ['只读'],
        organizationUnitIds: ['ou-1'],
      }),
      expect.any(Function),
    );
  });
});
