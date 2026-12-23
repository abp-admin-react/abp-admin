import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';
import type { MenuTreeDto } from './menus';
import type { PagedResult } from './types';

export type TenantPackageDto = {
  id: string;
  name: string;
  remark?: string | null;
  menuCount: number;
};

export type TenantPackageCreateDto = {
  name: string;
  remark?: string | null;
};

export type TenantPackageMenuSelectionDto = {
  tree: MenuTreeDto[];
  checkedMenuIds: string[];
};

const BASE = '/api/app/tenant-package';

export async function getTenantPackages(
  params: {
    current?: number;
    pageSize?: number;
    filter?: string;
  },
  signal?: AbortSignal,
) {
  return request<PagedResult<TenantPackageDto>>(BASE, {
    method: 'GET',
    signal,
    params: {
      Filter: params.filter,
      SkipCount: ((params.current ?? 1) - 1) * (params.pageSize ?? 10),
      MaxResultCount: params.pageSize ?? 10,
    },
  });
}

export async function createTenantPackage(data: TenantPackageCreateDto) {
  return request<TenantPackageDto>(BASE, { method: 'POST', data });
}

export async function updateTenantPackage(
  id: string,
  data: TenantPackageCreateDto,
) {
  return request<TenantPackageDto>(`${BASE}/${id}`, { method: 'PUT', data });
}

export async function deleteTenantPackage(id: string) {
  return request(`${BASE}/${id}`, { method: 'DELETE' });
}

export async function getPackageMenuSelection(id: string) {
  return request<TenantPackageMenuSelectionDto>(
    `${BASE}/${id}/menu-selection`,
    { method: 'GET' },
  );
}

export async function updatePackageMenuSelection(
  id: string,
  menuIds: string[],
) {
  return request(`${BASE}/${id}/menu-selection`, {
    method: 'PUT',
    data: { menuIds },
  });
}

export async function previewTenantPackage(
  tenantId: string,
  packageId: string | null,
  actorId: string,
  signal: AbortSignal,
) {
  return request<{ added: string[]; removed: string[]; previewStamp: string }>(
    `/api/app/tenant/${tenantId}/package-preview`,
    {
      method: 'POST',
      data: { packageId },
      expectedUserId: actorId,
      expectedTenantId: null,
      signal,
    },
  );
}

export async function applyTenantPackage(
  tenantId: string,
  packageId: string | null,
  previewStamp: string,
  actorId: string,
) {
  return request(`/api/app/tenant/${tenantId}/apply-package`, {
    method: 'POST',
    data: { packageId, previewStamp },
    expectedUserId: actorId,
    expectedTenantId: null,
  });
}

export function queryTenantPackages(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<TenantPackageDto>(`${BASE}/query`, input, signal);
}
