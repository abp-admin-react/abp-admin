import { request } from '@umijs/max';
import type { AbpValidationError } from '@/requestErrorConfig';
import { type GridQuery, postGridQuery } from './gridQuery';
import type { OrganizationUnitDto } from './identityAdmin';
import type { PagedResult } from './types';
import type { NicknameProperties } from './userNickname';

export type IdentityUserDto = {
  id: string;
  userName: string;
  name?: string | null;
  surname?: string | null;
  email: string;
  emailConfirmed?: boolean;
  phoneNumber?: string | null;
  phoneNumberConfirmed?: boolean;
  twoFactorEnabled?: boolean | null;
  isActive: boolean;
  lockoutEnabled: boolean;
  accessFailedCount?: number;
  lockoutEnd?: string | null;
  creationTime?: string;
  lastPasswordChangeTime?: string | null;
  concurrencyStamp?: string;
  extraProperties?: NicknameProperties;
};

export type IdentityRoleDto = {
  id: string;
  name: string;
  isDefault?: boolean;
  isPublic?: boolean;
  isStatic?: boolean;
  concurrencyStamp?: string;
  extraProperties?: { Remark?: string | null };
};

export type IdentityUserGridRowDto = Required<
  Omit<
    IdentityUserDto,
    | 'extraProperties'
    | 'emailConfirmed'
    | 'phoneNumberConfirmed'
    | 'lockoutEnabled'
    | 'accessFailedCount'
  >
> & {
  nickname: string | null;
  admission: 'pending' | 'enabled' | 'revoked';
  employeeVersion: string | null;
  memberId: string | null;
  isBuiltIn: boolean;
  canViewContact: boolean;
  canViewSecurity: boolean;
  canUpdate: boolean;
  canExport: boolean;
  canDelete: boolean;
  canManageAccess: boolean;
  canManageDepartments: boolean;
  canManageRoles: boolean;
  canManagePermissions: boolean;
  canImpersonate: boolean;
  emailConfirmed: boolean | null;
  phoneNumberConfirmed: boolean | null;
  isLocked: boolean | null;
  lockoutEnabled: boolean | null;
  accessFailedCount: number | null;
  status: 'active' | 'inactive' | 'locked';
};

export type ChangeEmployeeAccessInput = {
  enabled: boolean | null;
  expectedVersion: string | null;
};

export function changeEmployeeAccess(
  id: string,
  data: ChangeEmployeeAccessInput,
) {
  return request<void>(`/api/app/employee-access/${encodeURIComponent(id)}`, {
    method: 'PUT',
    data,
  });
}

const userGridPath = '/api/app/identity-user-search/query';

export function queryIdentityUsers(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<IdentityUserGridRowDto>(userGridPath, input, signal);
}

export function searchUserOptions(keyword = '', maxResultCount = 20) {
  const data: GridQuery = {
    keyword: keyword.trim(),
    skipCount: 0,
    maxResultCount,
    filters: [],
    sort: [{ field: 'nickname', direction: 'asc' }],
  };
  return request<PagedResult<IdentityUserGridRowDto>>(userGridPath, {
    method: 'POST',
    data,
  });
}

export type IdentityUserUpdateDto = {
  userName: string;
  email: string;
  password?: string;
  name?: string;
  surname?: string;
  phoneNumber?: string;
  isActive: boolean;
  lockoutEnabled: boolean;
  roleNames?: string[];
  concurrencyStamp?: string;
  extraProperties?: NicknameProperties;
};

export type EmployeeDepartmentDto = OrganizationUnitDto & {
  roleNames: string[];
  isMember: boolean;
};

export function getEmployeeDepartments(userId?: string) {
  return request<EmployeeDepartmentDto[]>(
    '/api/identity/users/department-options',
    {
      params: { userId },
    },
  );
}

export type CreateUserWithNicknameDto = {
  nickname: string | null;
  email: string;
  password: string;
  name?: string | null;
  surname?: string | null;
  phoneNumber?: string | null;
  isActive: boolean;
  lockoutEnabled: boolean;
  roleNames?: string[] | null;
  organizationUnitIds?: string[] | null;
};

export function createUserByNickname(
  data: CreateUserWithNicknameDto,
  onValidationErrors: (errors: AbpValidationError[]) => boolean,
) {
  return request<IdentityUserDto>('/api/identity/users/by-nickname', {
    method: 'POST',
    data,
    onValidationErrors,
  });
}

export function getUser(id: string) {
  return request<IdentityUserDto>(
    `/api/identity/users/${encodeURIComponent(id)}`,
    {
      method: 'GET',
    },
  );
}

export type UpdateEmployeeWithDepartmentsDto = IdentityUserUpdateDto & {
  expectedOrganizationUnitIds: string[];
  organizationUnitIds: string[];
};

export async function updateUser(
  id: string,
  data: IdentityUserUpdateDto | UpdateEmployeeWithDepartmentsDto,
  onValidationErrors?: (errors: AbpValidationError[]) => boolean,
) {
  const suffix = 'organizationUnitIds' in data ? '/with-departments' : '';
  return request<IdentityUserDto>(`/api/identity/users/${id}${suffix}`, {
    method: 'PUT',
    data,
    onValidationErrors,
  });
}

export async function deleteUser(id: string) {
  return request(`/api/identity/users/${id}`, { method: 'DELETE' });
}

export async function getUserDirectRoleNames(id: string) {
  return request<{ items: string[] }>(
    `/api/app/identity-user-admin/${id}/direct-role-names`,
    { method: 'GET' },
  );
}

export async function getUserEffectiveRoleNames(id: string) {
  const result = await request<{ items?: IdentityRoleDto[] }>(
    `/api/identity/users/${id}/roles`,
    { method: 'GET' },
  );
  return (result.items ?? [])
    .map((item) => item.name)
    .filter((name): name is string => !!name);
}

export async function getRoles(params: {
  current?: number;
  pageSize?: number;
  filter?: string;
  sorting?: string;
}) {
  const maxResultCount = params.pageSize ?? 10;
  const skipCount = ((params.current ?? 1) - 1) * maxResultCount;
  return request<PagedResult<IdentityRoleDto>>('/api/identity/roles', {
    method: 'GET',
    params: {
      Filter: params.filter,
      Sorting: params.sorting,
      SkipCount: skipCount,
      MaxResultCount: maxResultCount,
    },
  });
}

export async function getAllRoles() {
  return request<{ items: IdentityRoleDto[] }>('/api/identity/roles/all', {
    method: 'GET',
  });
}

export async function getAssignableRoles() {
  return request<{ items: IdentityRoleDto[] }>(
    '/api/identity/users/assignable-roles',
    { method: 'GET' },
  );
}

export type RoleWriteContext = {
  expectedUserId: string;
  expectedTenantId: string | null;
};

export async function createRole(
  data: {
    name: string;
    isDefault?: boolean;
    isPublic?: boolean;
    extraProperties?: IdentityRoleDto['extraProperties'];
  },
  context: RoleWriteContext,
) {
  return request<IdentityRoleDto>('/api/identity/roles', {
    method: 'POST',
    ...context,
    showRequestError: true,
    data,
  });
}

export async function updateRole(
  id: string,
  data: {
    name: string;
    isDefault?: boolean;
    isPublic?: boolean;
    concurrencyStamp?: string;
    extraProperties?: IdentityRoleDto['extraProperties'];
  },
  context: RoleWriteContext,
) {
  return request<IdentityRoleDto>(`/api/identity/roles/${id}`, {
    method: 'PUT',
    ...context,
    showRequestError: true,
    data,
  });
}

export async function deleteRole(id: string, context: RoleWriteContext) {
  return request(`/api/identity/roles/${id}`, {
    method: 'DELETE',
    ...context,
    showRequestError: true,
  });
}

export interface RoleUserDto {
  nickname: string | null;
  id: string;
  userName: string;
  name: string | null;
  email: string | null;
  phoneNumber: string | null;
  isActive: boolean;
  lockoutEnd: string | null;
  creationTime: string;
}

export async function lockUser(id: string) {
  return request(`/api/app/identity-user-admin/${id}/lock`, { method: 'POST' });
}

export async function unlockUser(id: string) {
  return request(`/api/app/identity-user-admin/${id}/unlock`, {
    method: 'POST',
  });
}

export async function setUserTwoFactorEnabled(id: string, enabled: boolean) {
  return request(`/api/app/identity-user-admin/${id}/set-two-factor-enabled`, {
    method: 'POST',
    data: { enabled },
  });
}

export type UserTwoFactorStatusDto = {
  userId: string;
  twoFactorEnabled: boolean;
};

export async function getTwoFactorStatuses(
  userIds: string[],
): Promise<UserTwoFactorStatusDto[]> {
  const query = userIds
    .map((id) => `userIds=${encodeURIComponent(id)}`)
    .join('&');
  return request<UserTwoFactorStatusDto[]>(
    `/api/app/identity-user-admin/two-factor-statuses?${query}`,
    { method: 'GET' },
  );
}

export async function resetUserPassword(
  user: IdentityUserGridRowDto,
  password: string,
  canViewContact: boolean,
) {
  return updateUser(user.id, {
    userName: user.userName || user.id,
    email: user.email,
    name: user.name ?? undefined,
    surname: user.surname ?? undefined,
    phoneNumber: canViewContact ? (user.phoneNumber ?? undefined) : undefined,
    isActive: user.isActive,
    lockoutEnabled: user.lockoutEnabled ?? true,
    password,
    concurrencyStamp: user.concurrencyStamp,
  });
}

export type UserExportResultDto = {
  isQueued: boolean;
  message?: string;
};

export type UserExportFileDto = {
  id: string;
  fileName: string;
  creationTime: string;
};

export class InvalidEmployeeExportError extends Error {}

function downloadSheet(file: Blob, fileName: string) {
  if (
    !file?.size ||
    file.type.split(';')[0] !==
      'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
  )
    throw new InvalidEmployeeExportError(
      '没有收到有效的 Excel 文件，请重新导出。',
    );
  const link = document.createElement('a');
  const url = URL.createObjectURL(file);
  link.href = url;
  link.download = fileName;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export async function exportIdentityUserQuery(
  input: GridQuery,
  background = false,
): Promise<UserExportResultDto> {
  const response = await request<Blob>(
    '/api/app/identity-user-admin/export-query',
    {
      method: 'POST',
      data: input,
      ...(background && { params: { background: true } }),
      responseType: 'blob',
      getResponse: true,
    },
  );
  if (response.status === 202) {
    return JSON.parse(await response.data.text()) as UserExportResultDto;
  }
  downloadSheet(response.data, '用户列表.xlsx');
  return { isQueued: false, message: '' };
}

export function getUserExportFiles(signal: AbortSignal) {
  return request<UserExportFileDto[]>(
    '/api/app/identity-user-admin/export-files',
    {
      method: 'GET',
      signal,
      skipErrorHandler: true,
    },
  );
}

export async function downloadExportFile(
  file: UserExportFileDto,
  signal: AbortSignal,
) {
  const bytes = await request<Blob>(
    `/api/app/identity-user-admin/export-file/${encodeURIComponent(file.id)}`,
    { method: 'GET', responseType: 'blob', signal, skipErrorHandler: true },
  );
  if (!signal.aborted) downloadSheet(bytes, file.fileName);
}

export async function requireChangePasswordOnNextLogin(id: string) {
  return request(
    `/api/app/identity-user-admin/${id}/require-change-password-on-next-login`,
    {
      method: 'POST',
    },
  );
}

export type AccountStatusDto = {
  shouldChangePassword: boolean;
  reason?: string;
  nickname?: string | null;
};

export async function getCurrentAccountStatus() {
  return request<AccountStatusDto>(
    '/api/app/identity-user-admin/current-account-status',
    {
      method: 'GET',
    },
  );
}

export function queryRoles(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<IdentityRoleDto>(
    '/api/app/role-user-admin/query-roles',
    input,
    signal,
  );
}

export function queryRoleUsers(
  roleId: string,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<RoleUserDto>(
    `/api/app/role-user-admin/query?roleId=${encodeURIComponent(roleId)}`,
    input,
    signal,
  );
}

export type RoleHolderDto = {
  id: string;
  displayName: string | null;
  isDirect: boolean;
  departmentIds: string[];
};

export type RoleUsageDto = PagedResult<RoleHolderDto> & {
  directCount: number;
  holderCount: number;
  departments: { id: string; displayName: string }[];
};

export function queryRoleUsage(
  roleId: string,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<RoleHolderDto, RoleUsageDto>(
    `/api/app/role-user-admin/usage?roleId=${encodeURIComponent(roleId)}`,
    input,
    signal,
  );
}
