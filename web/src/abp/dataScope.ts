import { request } from '@umijs/max';
import { isNotFound } from '@/requestErrorConfig';

export enum DataScopePurpose {
  Business = 0,
  Employee = 1,
}

export enum DataScopeType {
  All = 0,
  CurrentOuAndChildren = 1,
  CurrentOu = 2,
  Custom = 3,
  SelfOnly = 4,
}

export const DataScopeTypeLabels: Record<DataScopeType, string> = {
  [DataScopeType.All]: '全部数据',
  [DataScopeType.CurrentOuAndChildren]: '当前组织单元及子级',
  [DataScopeType.CurrentOu]: '仅当前组织单元',
  [DataScopeType.Custom]: '自定义组织单元',
  [DataScopeType.SelfOnly]: '仅本人数据',
};

export type RoleDataScopeDto = {
  id: string;
  tenantId: string | null;
  roleName: string;
  purpose: DataScopePurpose;
  scopeType: DataScopeType;
  customOrganizationUnitIds: string[];
};

export type CreateUpdateRoleDataScopeDto = {
  roleName: string;
  purpose?: DataScopePurpose;
  scopeType: DataScopeType;
  customOrganizationUnitIds?: string[];
};

export async function getRoleDataScopeByRoleName(
  roleName: string,
  purpose?: DataScopePurpose,
) {
  return request<RoleDataScopeDto>('/api/app/role-data-scope/by-role-name', {
    method: 'GET',
    params: {
      RoleName: roleName,
      ...(purpose !== undefined && { Purpose: purpose }),
    },
    skipErrorHandler: true,
  });
}

async function createRoleDataScope(data: CreateUpdateRoleDataScopeDto) {
  return request<RoleDataScopeDto>('/api/app/role-data-scope', {
    method: 'POST',
    data,
  });
}

async function updateRoleDataScope(
  id: string,
  data: CreateUpdateRoleDataScopeDto,
) {
  return request<RoleDataScopeDto>(`/api/app/role-data-scope/${id}`, {
    method: 'PUT',
    data,
  });
}

export async function saveRoleDataScope(data: CreateUpdateRoleDataScopeDto) {
  let existingId: string | undefined;
  try {
    existingId = (await getRoleDataScopeByRoleName(data.roleName, data.purpose))
      .id;
  } catch (error) {
    if (!isNotFound(error)) throw error;
  }
  return existingId
    ? updateRoleDataScope(existingId, data)
    : createRoleDataScope(data);
}
