import { QueryObserver } from '@tanstack/react-query';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { AppInitialState } from '@/app';
import { queryClient } from '@/queryClient';
import {
  applySessionPermissions,
  refreshRolePermissionSession,
} from './rolePermissionSession';
import type { AbpApplicationConfiguration } from './types';

const mocks = vi.hoisted(() => ({
  getApplicationConfiguration: vi.fn(),
  getTenantId: vi.fn(),
}));

vi.mock('./config', () => ({
  getApplicationConfiguration: mocks.getApplicationConfiguration,
}));
vi.mock('./tenant', () => ({ getTenantId: mocks.getTenantId }));

function configuration(
  grantedPolicies: Record<string, boolean>,
  tenantId = 'tenant-a',
): AbpApplicationConfiguration {
  return {
    currentUser: { id: 'user-a', isAuthenticated: true, roles: ['Auditor'] },
    currentTenant: { id: tenantId },
    auth: { grantedPolicies },
  };
}

let generation = 0;

function session() {
  const initialState: AppInitialState = {
    currentUser: { userid: 'user-a', roles: ['Auditor'], avatar: '/avatar' },
    currentTenant: { id: 'tenant-a' },
    grantedPolicies: { Before: true },
    sessionGeneration: ++generation,
  };
  let current: AppInitialState | undefined = initialState;
  const setInitialState = vi.fn<
    Parameters<typeof refreshRolePermissionSession>[2]
  >((update) => {
    current = update(current);
  });
  return {
    initialState,
    setInitialState,
    getCurrent: () => current,
    replace: (next: AppInitialState) => {
      current = next;
    },
  };
}

describe('refreshRolePermissionSession', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.getTenantId.mockReturnValue('tenant-a');
  });

  it('replaces access and invalidates the menu for a role the current user holds', async () => {
    const store = session();
    mocks.getApplicationConfiguration.mockResolvedValue(
      configuration({ After: true }),
    );

    await refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );

    expect(store.getCurrent()).toMatchObject({
      grantedPolicies: { After: true },
      rolePermissionRevision: 1,
      currentUser: { roles: ['Auditor'], avatar: '/avatar' },
    });
    expect(store.getCurrent()?.grantedPolicies).not.toHaveProperty('Before');
  });

  it('skips other roles and a tenant already switched in another tab', async () => {
    const store = session();
    await refreshRolePermissionSession(
      'Reviewer',
      store.initialState,
      store.setInitialState,
    );
    mocks.getTenantId.mockReturnValue('tenant-b');
    await refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );

    expect(mocks.getApplicationConfiguration).not.toHaveBeenCalled();
  });

  it('本人角色保存先于实时通知时清理原先范围的查询', async () => {
    const store = session();
    store.initialState.dataScopeVersion = 'all';
    mocks.getApplicationConfiguration.mockResolvedValue({
      ...configuration({ Before: true }),
      extraProperties: { dataScopeVersion: 'self' },
    });
    const key = [
      'workbench',
      'tenant-a',
      'user-a',
      store.initialState.sessionGeneration,
      'all',
      'tasks',
      'orders',
    ];
    const other = [
      'workbench',
      'tenant-a',
      'user-a',
      generation + 1,
      'self',
      'tasks',
      'orders',
    ];
    queryClient.setQueryData(key, ['旧范围']);
    queryClient.setQueryData(other, ['另一会话']);
    const observer = new QueryObserver(queryClient, {
      queryKey: key,
      staleTime: Infinity,
    });
    const unsubscribe = observer.subscribe(() => {});
    try {
      await refreshRolePermissionSession(
        'Auditor',
        store.initialState,
        store.setInitialState,
      );
      expect(store.getCurrent()?.dataScopeVersion).toBe('self');
      expect(queryClient.getQueryData(key)).toBeUndefined();
      expect(queryClient.getQueryData(other)).toEqual(['另一会话']);
    } finally {
      unsubscribe();
      queryClient.removeQueries({ queryKey: key });
      queryClient.removeQueries({ queryKey: other });
    }
  });

  it('复核更新当前员工会话的直接登录和内置标记，缺失时收起专属操作', () => {
    const { initialState } = session();
    const employeeSession = { direct: true, isBuiltIn: false };
    const configurationWithSession = {
      ...configuration({ Before: true }),
      extraProperties: { employeeSession },
    };
    const direct = applySessionPermissions(
      initialState,
      initialState,
      configurationWithSession,
    );
    expect(direct?.currentUser?.employeeSession).toEqual(employeeSession);
    expect(
      applySessionPermissions(direct, direct, configurationWithSession),
    ).toBe(direct);
    const indirect = applySessionPermissions(direct, direct, {
      ...configurationWithSession,
      extraProperties: { employeeSession: { direct: false, isBuiltIn: true } },
    });
    expect(indirect?.currentUser?.employeeSession).toEqual({
      direct: false,
      isBuiltIn: true,
    });
    expect(
      applySessionPermissions(
        indirect,
        indirect,
        configuration({ Before: true }),
      )?.currentUser?.employeeSession,
    ).toBeUndefined();
  });

  it('ignores a response for a different tenant', async () => {
    const store = session();
    mocks.getApplicationConfiguration.mockResolvedValue(
      configuration({ Outside: true }, 'tenant-b'),
    );

    await refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );

    expect(store.setInitialState).not.toHaveBeenCalled();
  });
  it('keeps unchanged effective permissions and discards an observation from an earlier revision', () => {
    const { initialState } = session();
    const config = configuration({ Before: true, Absent: false });
    expect(applySessionPermissions(initialState, initialState, config)).toBe(
      initialState,
    );
    const newer = {
      ...initialState,
      rolePermissionRevision: 1,
      grantedPolicies: { New: true },
    };
    expect(applySessionPermissions(newer, initialState, config)).toBe(newer);
  });

  it('does not update a replacement session for the same user and tenant', async () => {
    const store = session();
    const nextSession = session().initialState;
    const pending = Promise.withResolvers<AbpApplicationConfiguration>();
    mocks.getApplicationConfiguration.mockReturnValue(pending.promise);

    const refresh = refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );
    store.replace(nextSession);
    pending.resolve(configuration({ OldSession: true }));
    await refresh;

    expect(store.getCurrent()).toBe(nextSession);
  });

  it('keeps the newest refresh when responses complete out of order', async () => {
    const store = session();
    const old = Promise.withResolvers<AbpApplicationConfiguration>();
    mocks.getApplicationConfiguration
      .mockReturnValueOnce(old.promise)
      .mockResolvedValueOnce(configuration({ New: true }));

    const previous = refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );
    await refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );
    old.resolve(configuration({ Old: true }));
    await previous;

    expect(store.getCurrent()?.grantedPolicies).toEqual({ New: true });
    expect(store.getCurrent()?.rolePermissionRevision).toBe(1);
  });

  it('ignores a save from the previous login while the new login refreshes', async () => {
    const previous = session();
    const active = session();
    const pending = Promise.withResolvers<AbpApplicationConfiguration>();
    mocks.getApplicationConfiguration.mockReturnValueOnce(pending.promise);
    const refresh = refreshRolePermissionSession(
      'Auditor',
      active.initialState,
      active.setInitialState,
    );
    await refreshRolePermissionSession(
      'Auditor',
      previous.initialState,
      active.setInitialState,
    );
    pending.resolve(configuration({ Active: true }));
    await refresh;

    expect(mocks.getApplicationConfiguration).toHaveBeenCalledTimes(1);
    expect(active.getCurrent()?.grantedPolicies).toEqual({ Active: true });
  });

  it('discards a response from another account and a response arriving after logout', async () => {
    const store = session();
    mocks.getApplicationConfiguration.mockResolvedValueOnce({
      ...configuration({ OtherAccount: true }),
      currentUser: { id: 'user-b', isAuthenticated: true },
    });
    await refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );
    expect(store.setInitialState).not.toHaveBeenCalled();

    const pending = Promise.withResolvers<AbpApplicationConfiguration>();
    mocks.getApplicationConfiguration.mockReturnValueOnce(pending.promise);
    const refresh = refreshRolePermissionSession(
      'Auditor',
      store.initialState,
      store.setInitialState,
    );
    const signedOut: AppInitialState = {};
    store.replace(signedOut);
    pending.resolve(configuration({ Stale: true }));
    await refresh;
    expect(store.getCurrent()).toBe(signedOut);
  });
});
