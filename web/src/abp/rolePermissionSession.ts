import type { AppInitialState } from '@/app';
import { queryClient, workbenchQueryKey } from '@/queryClient';
import { getApplicationConfiguration } from './config';
import { getTenantId } from './tenant';
import type { AbpApplicationConfiguration } from './types';

export type UpdateInitialState = (
  update: (state: AppInitialState | undefined) => AppInitialState | undefined,
) => Promise<void> | void;

let latestRefresh = 0;
let latestSessionGeneration = 0;
const emptyPolicies: Record<string, boolean> = {};

export function applySessionPermissions(
  current: AppInitialState | undefined,
  expected: AppInitialState | undefined,
  configuration: AbpApplicationConfiguration,
  afterRoleEdit = false,
): AppInitialState | undefined {
  const account = configuration.currentUser;
  const tenant = expected?.currentTenant?.id ?? undefined;
  const requestTenant = getTenantId();
  if (
    !current?.sessionGeneration ||
    current.tenantMissing ||
    current.sessionGeneration !== expected?.sessionGeneration ||
    current.rolePermissionRevision !== expected.rolePermissionRevision ||
    !account?.isAuthenticated ||
    !account.id ||
    account.id !== expected.currentUser?.userid ||
    account.id !== current.currentUser?.userid ||
    (current.currentTenant?.id ?? undefined) !== tenant ||
    (configuration.currentTenant?.id ?? undefined) !== tenant ||
    (requestTenant && requestTenant !== tenant)
  )
    return current;
  const policies = configuration.auth?.grantedPolicies ?? emptyPolicies;
  const roles = account.roles ?? [];
  const employeeSession = configuration.extraProperties?.employeeSession;
  const oldPolicies = current.grantedPolicies ?? {};
  const oldRoles = current.currentUser.roles ?? [];
  const dataScopeVersion =
    configuration.extraProperties?.dataScopeVersion ?? current.dataScopeVersion;
  const modules = configuration.extraProperties?.modules;
  const newerModules =
    modules && modules.version > (current.moduleAvailability?.version ?? -1);
  if (
    !newerModules &&
    !afterRoleEdit &&
    dataScopeVersion === current.dataScopeVersion &&
    employeeSession?.direct === current.currentUser.employeeSession?.direct &&
    employeeSession?.isBuiltIn ===
      current.currentUser.employeeSession?.isBuiltIn &&
    Object.keys(policies).every(
      (key) => !!policies[key] === !!oldPolicies[key],
    ) &&
    Object.keys(oldPolicies).every(
      (key) => !!policies[key] === !!oldPolicies[key],
    ) &&
    roles.length === oldRoles.length &&
    roles.every((role) => oldRoles.includes(role))
  )
    return current;
  return {
    ...current,
    currentUser: {
      ...current.currentUser,
      roles,
      employeeSession,
    },
    grantedPolicies: policies,
    ...(newerModules && { moduleAvailability: modules }),
    dataScopeVersion,
    rolePermissionRevision: (current.rolePermissionRevision ?? 0) + 1,
  };
}

export async function refreshRolePermissionSession(
  roleName: string,
  initialState: AppInitialState | undefined,
  setInitialState: UpdateInitialState,
) {
  const user = initialState?.currentUser;
  if (
    !initialState?.sessionGeneration ||
    initialState.tenantMissing ||
    !user?.userid ||
    !user.roles?.includes(roleName)
  ) {
    return;
  }

  const tenantId = initialState.currentTenant?.id ?? undefined;
  const requestTenantId = getTenantId();
  if (requestTenantId && requestTenantId !== tenantId) return;

  if (initialState.sessionGeneration < latestSessionGeneration) return;
  latestSessionGeneration = initialState.sessionGeneration;
  const refresh = ++latestRefresh;
  const configuration = await getApplicationConfiguration();
  const refreshedUser = configuration.currentUser;
  if (refresh !== latestRefresh || getTenantId() !== requestTenantId) {
    return;
  }

  if (!refreshedUser?.isAuthenticated) {
    throw new Error('当前会话不可用');
  }
  if (
    refreshedUser.id !== user.userid ||
    (configuration.currentTenant?.id ?? undefined) !== tenantId
  ) {
    return;
  }

  const scope = configuration.extraProperties?.dataScopeVersion;
  if (scope !== undefined && scope !== initialState.dataScopeVersion) {
    queryClient.removeQueries({ queryKey: workbenchQueryKey(initialState) });
  }

  await setInitialState((current) => {
    if (refresh !== latestRefresh || getTenantId() !== requestTenantId) {
      return current;
    }

    return applySessionPermissions(current, initialState, configuration, true);
  });
}
