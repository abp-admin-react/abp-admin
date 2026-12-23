import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App as AntdApp } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type {
  PermissionGroup,
  PermissionListResult,
  PermissionProvider,
} from '@/abp/permissions';
import PermissionModal from './PermissionModal';

const mocks = vi.hoisted(() => ({
  getPermissions: vi.fn(),
  updatePermissions: vi.fn(),
  close: vi.fn(),
  actor: 'operator',
  allowed: true,
  tenant: undefined as string | undefined,
}));
vi.mock('@/abp/permissions', () => mocks);
vi.mock('@/abp/tenant', () => ({ getTenantId: () => mocks.tenant }));
vi.mock('@umijs/max', () => ({
  useAccess: () => ({
    canManageUserPermissions: mocks.allowed,
    canManageOpenIddictApplicationPermissions: mocks.allowed,
  }),
  useModel: () => ({
    initialState: {
      currentUser: { userid: mocks.actor },
      sessionGeneration: 1,
    },
  }),
}));
const expectedContext = expect.objectContaining({
  userId: 'operator',
  tenantId: undefined,
});

const groups: PermissionGroup[] = [
  {
    name: 'Orders',
    displayName: '订单',
    permissions: [
      { name: 'Orders', displayName: '查看订单', isGranted: false },
      {
        name: 'Orders.Edit',
        displayName: '编辑订单',
        parentName: 'Orders',
        isGranted: false,
      },
    ],
  },
  {
    name: 'Settings',
    displayName: '设置',
    permissions: [
      { name: 'Settings', displayName: '系统设置', isGranted: true },
    ],
  },
];

function result(items = groups): PermissionListResult {
  return { entityDisplayName: '测试用户', groups: items };
}

function modal(providerName: PermissionProvider = 'U', providerKey = 'user-1') {
  return (
    <AntdApp>
      <PermissionModal
        open
        title="功能权限"
        providerName={providerName}
        providerKey={providerKey}
        onClose={mocks.close}
      />
    </AntdApp>
  );
}

const saveButton = () => screen.getByRole('button', { name: /OK$/ });
const checkbox = (name: string) =>
  within(
    screen.getByRole('treeitem', { name: new RegExp(`${name}$`) }),
  ).getByRole('checkbox');

describe('按组管理权限', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.actor = 'operator';
    mocks.allowed = true;
    mocks.tenant = undefined;
    mocks.getPermissions.mockResolvedValue(result());
    mocks.updatePermissions.mockResolvedValue(undefined);
  });

  it.each(['U', 'C'] as const)(
    '父子独立，跨组只提交明确改动的项目 %s',
    async (provider) => {
      render(modal(provider));
      await screen.findByRole('tab', { name: '订单' });
      expect(saveButton()).toBeDisabled();
      expect(screen.getByRole('tab', { name: '订单' })).toHaveAttribute(
        'aria-selected',
        'true',
      );
      fireEvent.click(checkbox('查看订单'));
      expect(checkbox('编辑订单')).not.toBeChecked();
      fireEvent.click(checkbox('查看订单'));
      fireEvent.click(checkbox('编辑订单'));
      expect(checkbox('查看订单')).not.toBeChecked();
      fireEvent.click(screen.getByRole('tab', { name: '设置' }));
      expect(checkbox('系统设置')).toBeChecked();
      fireEvent.click(checkbox('系统设置'));
      fireEvent.click(screen.getByRole('tab', { name: '订单' }));
      expect(checkbox('编辑订单')).toBeChecked();
      expect(screen.getByText(/本次改动 2 项/)).toBeTruthy();
      mocks.getPermissions.mockResolvedValueOnce(
        result(
          groups.map((group) => ({
            ...group,
            permissions: group.permissions.map((item) => ({
              ...item,
              isGranted: item.name !== 'Settings',
            })),
          })),
        ),
      );
      fireEvent.click(saveButton());
      await waitFor(() =>
        expect(mocks.updatePermissions).toHaveBeenCalledWith(
          provider,
          'user-1',
          [
            { name: 'Orders.Edit', isGranted: true },
            { name: 'Settings', isGranted: false },
          ],
          expectedContext,
        ),
      );
      await waitFor(() => expect(mocks.close).toHaveBeenCalledOnce());
      expect(mocks.getPermissions).toHaveBeenCalledTimes(2);
      expect(mocks.getPermissions).toHaveBeenLastCalledWith(
        provider,
        'user-1',
        expectedContext,
      );
    },
  );

  it('锁定项不可更改且不会随其他权限一起提交', async () => {
    mocks.getPermissions.mockResolvedValueOnce(
      result([
        {
          name: 'Protected',
          displayName: '受保护权限',
          permissions: [
            {
              name: 'Locked.On',
              displayName: '锁定已授权',
              isGranted: true,
              isEditable: false,
            },
            {
              name: 'Locked.Off',
              displayName: '锁定未授权',
              isGranted: false,
              isEditable: false,
            },
            { name: 'Editable', displayName: '可编辑权限', isGranted: false },
          ],
        },
      ]),
    );
    render(modal());
    await screen.findByRole('tab', { name: '受保护权限' });
    fireEvent.click(checkbox('可编辑权限'));
    expect(checkbox('可编辑权限')).toBeChecked();
    expect(checkbox('锁定已授权')).toBeChecked();
    expect(checkbox('锁定未授权')).not.toBeChecked();
    expect(checkbox('锁定已授权')).toHaveAttribute('aria-disabled', 'true');
    mocks.getPermissions.mockResolvedValueOnce(
      result([
        {
          name: 'Protected',
          displayName: '受保护权限',
          permissions: [
            { name: 'Editable', displayName: '可编辑权限', isGranted: true },
          ],
        },
      ]),
    );
    fireEvent.click(saveButton());
    await waitFor(() =>
      expect(mocks.updatePermissions).toHaveBeenCalledWith(
        'U',
        'user-1',
        [{ name: 'Editable', isGranted: true }],
        expectedContext,
      ),
    );
    await waitFor(() => expect(mocks.close).toHaveBeenCalledOnce());
  });

  it('角色继承的权限不可当作个人权限撤回，撤回个人授权后仍可保留角色授权', async () => {
    const role = { providerName: 'R', providerKey: 'staff' };
    const user = { providerName: 'U', providerKey: 'user-1' };
    const granted = (direct: boolean) =>
      result([
        {
          ...groups[0],
          permissions: groups[0].permissions.map((item) => ({
            ...item,
            isGranted: true,
            grantedProviders:
              direct && item.name === 'Orders.Edit' ? [role, user] : [role],
          })),
        },
      ]);
    mocks.getPermissions
      .mockResolvedValueOnce(granted(true))
      .mockResolvedValueOnce(granted(false));
    render(modal());
    await screen.findByRole('tab', { name: '订单' });
    expect(checkbox('查看订单（由角色授予）')).not.toBeChecked();
    expect(checkbox('查看订单（由角色授予）')).not.toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(checkbox('编辑订单（另有角色授权）')).toBeChecked();
    fireEvent.click(checkbox('编辑订单（另有角色授权）'));
    fireEvent.click(saveButton());
    await waitFor(() => expect(mocks.close).toHaveBeenCalledOnce());
    expect(mocks.updatePermissions).toHaveBeenCalledWith(
      'U',
      'user-1',
      [{ name: 'Orders.Edit', isGranted: false }],
      expectedContext,
    );
  });

  it('已有角色授权时可明确增加一项个人授权，不带入其余角色权限', async () => {
    const response = (personal: boolean) =>
      result([
        {
          ...groups[0],
          permissions: groups[0].permissions.map((item) => ({
            ...item,
            isGranted: true,
            grantedProviders: [
              { providerName: 'R', providerKey: 'staff' },
              ...(personal && item.name === 'Orders.Edit'
                ? [{ providerName: 'U', providerKey: 'user-1' }]
                : []),
            ],
          })),
        },
      ]);
    mocks.getPermissions
      .mockResolvedValueOnce(response(false))
      .mockResolvedValueOnce(response(true));
    render(modal());
    await screen.findByRole('tab', { name: '订单' });
    fireEvent.click(checkbox('编辑订单（由角色授予）'));
    fireEvent.click(saveButton());
    await waitFor(() => expect(mocks.close).toHaveBeenCalledOnce());
    expect(mocks.updatePermissions).toHaveBeenCalledWith(
      'U',
      'user-1',
      [{ name: 'Orders.Edit', isGranted: true }],
      expectedContext,
    );
  });

  it('回读只有角色授权时，不把它当作已经添加个人授权', async () => {
    render(modal());
    await screen.findByRole('tab', { name: '订单' });
    fireEvent.click(checkbox('编辑订单'));
    mocks.getPermissions.mockResolvedValueOnce(
      result([
        {
          ...groups[0],
          permissions: [
            {
              ...groups[0].permissions[1],
              isGranted: true,
              grantedProviders: [{ providerName: 'R', providerKey: 'staff' }],
            },
          ],
        },
      ]),
    );
    fireEvent.click(saveButton());
    expect(
      await screen.findByText(/未生效或已不可见（编辑订单）/),
    ).toBeTruthy();
    expect(saveButton()).toBeDisabled();
    fireEvent.click(saveButton());
    expect(mocks.updatePermissions).toHaveBeenCalledOnce();
    expect(mocks.close).not.toHaveBeenCalled();
  });

  it.each(['未返回撤回项', '回读失败'] as const)(
    '客户端授权提交后%s时禁止再次提交',
    async (mode) => {
      render(modal('C', 'client'));
      fireEvent.click(await screen.findByRole('tab', { name: '设置' }));
      fireEvent.click(checkbox('系统设置'));
      if (mode === '回读失败')
        mocks.getPermissions.mockRejectedValueOnce(new Error('failed'));
      else mocks.getPermissions.mockResolvedValueOnce(result([]));
      fireEvent.click(saveButton());
      expect(
        await screen.findByText(
          mode === '回读失败' ? /回读失败/ : /未生效或已不可见（系统设置）/,
        ),
      ).toBeTruthy();
      expect(saveButton()).toBeDisabled();
      fireEvent.click(saveButton());
      expect(mocks.updatePermissions).toHaveBeenCalledOnce();
      expect(mocks.close).not.toHaveBeenCalled();
    },
  );

  it('切换目标后忽略原目标迟到的核对结果，不关闭新目标或禁用其编辑', async () => {
    const view = render(modal());
    await screen.findByRole('tab', { name: '订单' });
    fireEvent.click(checkbox('编辑订单'));
    const read = Promise.withResolvers<PermissionListResult>();
    mocks.getPermissions.mockReturnValueOnce(read.promise);
    fireEvent.click(saveButton());
    await waitFor(() => expect(mocks.getPermissions).toHaveBeenCalledTimes(2));
    view.rerender(modal('C', 'client'));
    await screen.findByRole('tab', { name: '订单' });
    await act(async () => read.resolve(result()));
    expect(mocks.close).not.toHaveBeenCalled();
    expect(screen.queryByText(/未生效或已不可见/)).toBeNull();
    expect(checkbox('编辑订单')).not.toBeChecked();
    fireEvent.click(checkbox('编辑订单'));
    expect(saveButton()).toBeEnabled();
  });

  it('切换目标读取中及失败后禁止保存，旧目标迟到的响应不能恢复保存', async () => {
    const view = render(modal());
    await screen.findByRole('tab', { name: '订单' });
    fireEvent.click(checkbox('编辑订单'));
    await waitFor(() => expect(saveButton()).toBeEnabled());
    const read = Promise.withResolvers<PermissionListResult>();
    mocks.getPermissions.mockReturnValueOnce(read.promise);
    view.rerender(modal('C', 'pending-client'));
    expect(saveButton()).toBeDisabled();
    fireEvent.click(saveButton());
    expect(mocks.updatePermissions).not.toHaveBeenCalled();
    mocks.getPermissions.mockRejectedValueOnce(new Error('read failed'));
    view.rerender(modal('U', 'failed-user'));
    expect(await screen.findByText('加载权限失败，请关闭后重试')).toBeTruthy();
    expect(saveButton()).toBeDisabled();
    await act(async () => read.resolve(result()));
    expect(screen.queryByRole('tab', { name: '订单' })).toBeNull();
    expect(saveButton()).toBeDisabled();
    fireEvent.click(saveButton());
    expect(mocks.updatePermissions).not.toHaveBeenCalled();
  });
  it.each(['operator', 'rights', 'tenant'])(
    '旧草稿在会话变化后失效 %s',
    async (scenario) => {
      mocks.getPermissions.mockResolvedValue(result());
      const view = render(modal());
      await screen.findByRole('tab', { name: '订单' });
      fireEvent.click(checkbox('编辑订单'));
      if (scenario === 'operator') mocks.actor = 'new-operator';
      if (scenario === 'rights') mocks.allowed = false;
      if (scenario === 'tenant') mocks.tenant = 'other-tenant';
      view.rerender(modal());
      await waitFor(() => expect(mocks.close).toHaveBeenCalled());
      expect(screen.queryByRole('dialog')).toBeNull();
      expect(mocks.getPermissions).toHaveBeenCalledTimes(1);
      expect(mocks.updatePermissions).not.toHaveBeenCalled();
    },
  );
});
