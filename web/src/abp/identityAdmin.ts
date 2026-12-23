import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';

export type OrganizationUnitDto = {
  id: string;
  parentId?: string | null;
  code: string;
  displayName: string;
};

export type OrganizationUnitUserDto = {
  id: string;
  canManageDepartments: boolean;
  userName: string;
  nickname: string | null;
  email: string | null;
};

export async function getOrganizationUnits() {
  return request<OrganizationUnitDto[]>('/api/app/organization-unit', {
    method: 'GET',
  });
}

export async function createOrganizationUnit(data: {
  displayName: string;
  parentId?: string;
}) {
  return request<OrganizationUnitDto>('/api/app/organization-unit', {
    method: 'POST',
    data,
  });
}

export async function updateOrganizationUnit(
  id: string,
  data: { displayName: string },
) {
  return request(`/api/app/organization-unit/${id}`, { method: 'PUT', data });
}

export async function deleteOrganizationUnit(id: string) {
  return request(`/api/app/organization-unit/${id}`, { method: 'DELETE' });
}

export async function moveOrganizationUnit(
  id: string,
  parentId?: string | null,
) {
  return request(`/api/app/organization-unit/${id}/move`, {
    method: 'POST',
    data: { parentId: parentId ?? null },
  });
}

export async function addOrganizationUnitMembers(
  id: string,
  userIds: string[],
) {
  return request(`/api/app/organization-unit/${id}/members`, {
    method: 'POST',
    data: userIds,
  });
}

export async function removeOrganizationUnitMember(id: string, userId: string) {
  return request(`/api/app/organization-unit/${id}/member/${userId}`, {
    method: 'DELETE',
  });
}

export async function addOrganizationUnitRoles(id: string, roleIds: string[]) {
  return request(`/api/app/organization-unit/${id}/roles`, {
    method: 'POST',
    data: roleIds,
  });
}

export async function removeOrganizationUnitRole(id: string, roleId: string) {
  return request(`/api/app/organization-unit/${id}/role/${roleId}`, {
    method: 'DELETE',
  });
}

export type ClaimTypeDto = {
  id: string;
  name: string;
  required: boolean;
  isStatic: boolean;
  regex?: string;
  description?: string;
  valueType: number;
};

export async function getAllClaimTypes() {
  return request<ClaimTypeDto[]>('/api/app/claim-type/lookup', {
    method: 'GET',
  });
}

export async function createClaimType(
  data: Partial<ClaimTypeDto> & { name: string },
) {
  return request('/api/app/claim-type', { method: 'POST', data });
}

export async function updateClaimType(id: string, data: Partial<ClaimTypeDto>) {
  return request(`/api/app/claim-type/${id}`, { method: 'PUT', data });
}

export async function deleteClaimType(id: string) {
  return request(`/api/app/claim-type/${id}`, { method: 'DELETE' });
}

export type ClaimValueDto = { claimType: string; claimValue: string };

export async function getUserClaims(userId: string) {
  return request<ClaimValueDto[]>(
    `/api/app/identity-claim/user-claims/${userId}`,
    {
      method: 'GET',
    },
  );
}

export async function updateUserClaims(
  userId: string,
  claims: ClaimValueDto[],
) {
  return request(`/api/app/identity-claim/user-claims/${userId}`, {
    method: 'PUT',
    data: claims,
  });
}

export async function getRoleClaims(roleId: string) {
  return request<ClaimValueDto[]>(
    `/api/app/identity-claim/role-claims/${roleId}`,
    {
      method: 'GET',
    },
  );
}

export async function updateRoleClaims(
  roleId: string,
  claims: ClaimValueDto[],
) {
  return request(`/api/app/identity-claim/role-claims/${roleId}`, {
    method: 'PUT',
    data: claims,
  });
}

export type SecurityLogDto = {
  id: string;
  creationTime: string;
  applicationName?: string;
  identity?: string;
  action?: string;
  userName?: string;
  clientId?: string;
  clientIpAddress?: string;
  browserInfo?: string;
  correlationId?: string;
};

export type IdentitySessionDto = {
  id: string;
  sessionId: string;
  userId: string;
  userDisplayName: string | null;
  device?: string;
  deviceInfo?: string;
  clientId?: string;
  ipAddresses?: string;
  ipRegion?: string | null;
  signedIn: string;
  lastAccessed?: string | null;
};

export async function revokeSession(id: string) {
  return request(`/api/app/identity-session/${id}/revoke`, { method: 'POST' });
}

export async function revokeAllSessionsByUser(userId: string) {
  return request(`/api/app/identity-session/revoke-all-by-user/${userId}`, {
    method: 'POST',
  });
}

export function queryClaimTypes(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<ClaimTypeDto>(
    '/api/app/claim-type/query',
    input,
    signal,
  );
}

export function querySecurityLogs(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<SecurityLogDto>(
    '/api/app/security-log/query',
    input,
    signal,
  );
}

export function querySessions(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<IdentitySessionDto>(
    '/api/app/identity-session/query',
    input,
    signal,
  );
}

export function queryOrganizationMembers(
  unitId: string,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<OrganizationUnitUserDto>(
    `/api/app/organization-unit/${encodeURIComponent(unitId)}/query-members`,
    input,
    signal,
  );
}

export function queryOrganizationRoles(
  unitId: string,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<{ id: string; name: string }>(
    `/api/app/organization-unit/${encodeURIComponent(unitId)}/query-roles`,
    input,
    signal,
  );
}
