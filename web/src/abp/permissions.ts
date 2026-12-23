import { request } from '@umijs/max';
import type { IdentityRoleDto } from './identity';

export type PermissionProvider = 'U' | 'C';
type RoleTarget = Pick<IdentityRoleDto, 'id' | 'name'>;
type PermissionChange = { name: string; isGranted: boolean };

export type PermissionGrantInfo = {
  name: string;
  displayName: string;
  parentName?: string;
  isGranted: boolean;
  isEditable?: boolean;
  grantedProviders?: { providerName: string; providerKey: string }[];
};

export type PermissionGroup = {
  name: string;
  displayName: string;
  permissions: PermissionGrantInfo[];
};

export type PermissionListResult = {
  entityDisplayName: string;
  groups: PermissionGroup[];
};

export type RoleMenuVisibility = {
  requiredPermissionName: string | null;
  anyPermissionNames: string[];
  hasOtherConditions: boolean;
};

export type RolePermissionMenu = {
  id: string;
  title: string;
  isCustomTitle: boolean;
  templateKey: string | null;
  name: string | null;
  path: string | null;
  icon: string | null;
  visibility?: RoleMenuVisibility;
  permissionNames: string[];
  primaryPermissionNames?: string[];
  children: RolePermissionMenu[];
};

export type RolePermissionUsage = {
  name: string;
  section: string;
  description: string;
  individualOnly: boolean;
};

export type RolePermissionListResult = PermissionListResult & {
  isDefault?: boolean;
  menuTree?: RolePermissionMenu[];
  permissionUsages?: RolePermissionUsage[];
};

export type PermissionRequestContext = {
  tenantId?: string;
  userId: string;
};

function permissionRequestOptions(context: PermissionRequestContext) {
  return {
    expectedTenantId: context.tenantId ?? null,
    expectedUserId: context.userId,
  };
}

function rolePermissionsPath(role: RoleTarget) {
  return `/api/identity/roles/${encodeURIComponent(role.id)}/permissions`;
}

export function getRolePermissions(
  role: RoleTarget,
  context: PermissionRequestContext,
) {
  return request<RolePermissionListResult>(rolePermissionsPath(role), {
    method: 'GET',
    ...permissionRequestOptions(context),
    params: { ExpectedRoleName: role.name },
  });
}

export function updateRolePermissions(
  role: RoleTarget,
  permissions: PermissionChange[],
  context: PermissionRequestContext,
  expectedPermissions?: PermissionChange[],
  expectedIsDefault?: boolean,
) {
  return request<void>(rolePermissionsPath(role), {
    method: 'PUT',
    ...permissionRequestOptions(context),
    data: {
      expectedRoleName: role.name,
      permissions,
      expectedPermissions,
      expectedIsDefault,
    },
  });
}

export async function getPermissions(
  providerName: PermissionProvider,
  providerKey: string,
  context: PermissionRequestContext,
) {
  return request<PermissionListResult>(
    '/api/permission-management/permissions',
    {
      method: 'GET',
      ...permissionRequestOptions(context),
      params: { providerName, providerKey },
    },
  );
}

export async function updatePermissions(
  providerName: PermissionProvider,
  providerKey: string,
  permissions: PermissionChange[],
  context: PermissionRequestContext,
) {
  if (providerName === 'U') {
    return request(
      `/api/identity/users/${encodeURIComponent(providerKey)}/direct-permissions`,
      {
        method: 'PUT',
        ...permissionRequestOptions(context),
        data: { permissions },
      },
    );
  }
  return request('/api/permission-management/permissions', {
    method: 'PUT',
    ...permissionRequestOptions(context),
    params: { providerName, providerKey },
    data: { permissions },
  });
}
