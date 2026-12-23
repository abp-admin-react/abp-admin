import { request } from '@umijs/max';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  getPermissions,
  getRolePermissions,
  updatePermissions,
  updateRolePermissions,
} from './permissions';

vi.mock('@umijs/max', () => ({ request: vi.fn() }));

const changes = [{ name: 'Orders.Edit', isGranted: true }];
const path = '/api/permission-management/permissions';
const role = { id: 'role-1', name: '财务 & 审计' };
const rolePath = '/api/identity/roles/role-1/permissions';

describe('权限请求的上下文', () => {
  beforeEach(() => vi.clearAllMocks());

  it('角色读取和写入使用编辑器打开时的账号及租户', async () => {
    const context = { tenantId: 'editor-tenant', userId: 'editor-account' };
    const opts = {
      expectedTenantId: 'editor-tenant',
      expectedUserId: 'editor-account',
    };

    await getRolePermissions(role, context);
    await updateRolePermissions(role, changes, context);

    expect(request).toHaveBeenNthCalledWith(1, rolePath, {
      ...opts,
      method: 'GET',
      params: { ExpectedRoleName: role.name },
    });
    expect(request).toHaveBeenNthCalledWith(2, rolePath, {
      ...opts,
      method: 'PUT',
      data: { expectedRoleName: role.name, permissions: changes },
    });
  });

  it('角色保存仅提交变更项和同名项预读时的授权状态', async () => {
    const before = [{ name: 'Orders.Edit', isGranted: false }];
    await updateRolePermissions(role, changes, { userId: 'admin' }, before);

    expect(request).toHaveBeenCalledWith(rolePath, {
      method: 'PUT',
      expectedTenantId: null,
      expectedUserId: 'admin',
      data: {
        expectedRoleName: role.name,
        permissions: changes,
        expectedPermissions: before,
      },
    });
  });

  it('宿主角色请求同样捕获明确的租户头状态', async () => {
    await getRolePermissions(role, { userId: 'host-account' });

    expect(request).toHaveBeenCalledWith(
      rolePath,
      expect.objectContaining({
        expectedTenantId: null,
        expectedUserId: 'host-account',
      }),
    );
  });

  it.each(['U', 'C'] as const)(
    '通用授权 %s 的读取与提交均绑定打开时的会话',
    async (providerName) => {
      const params = { providerName, providerKey: 'target-account' };
      const context = { userId: 'admin', tenantId: 'tenant' };
      const session = { expectedUserId: 'admin', expectedTenantId: 'tenant' };
      await getPermissions(providerName, params.providerKey, context);
      await updatePermissions(
        providerName,
        params.providerKey,
        changes,
        context,
      );
      expect(request).toHaveBeenNthCalledWith(1, path, {
        method: 'GET',
        params,
        ...session,
      });
      expect(request).toHaveBeenNthCalledWith(
        2,
        providerName === 'U'
          ? '/api/identity/users/target-account/direct-permissions'
          : path,
        {
          method: 'PUT',
          ...(providerName === 'U' ? {} : { params }),
          ...session,
          data: { permissions: changes },
        },
      );
    },
  );
});
