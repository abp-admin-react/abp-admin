import { request } from '@umijs/max';
import type { AbpValidationError } from '@/requestErrorConfig';
import { type GridQuery, postGridQuery } from './gridQuery';
import type { CreateTenantInput, TenantDto } from './types';

export async function createTenant(
  data: CreateTenantInput,
  onValidationErrors?: (errors: AbpValidationError[]) => boolean,
) {
  const path =
    data.editionId || data.packageId
      ? '/api/app/tenant/with-options'
      : '/api/multi-tenancy/tenants';
  return request<TenantDto>(path, {
    method: 'POST',
    data,
    onValidationErrors,
  });
}

export async function updateTenant(
  id: string,
  data: {
    name: string;
    concurrencyStamp?: string;
    extraProperties?: Record<string, unknown>;
  },
) {
  return request<TenantDto>(`/api/multi-tenancy/tenants/${id}`, {
    method: 'PUT',
    data,
  });
}

export type UpdateTenantSubscriptionDto = {
  concurrencyStamp: string;
  changeEdition: boolean;
  editionId?: string | null;
  changeExpiry: boolean;
  editionEndDateUtc?: string | null;
};

export function updateTenantSubscription(
  id: string,
  data: UpdateTenantSubscriptionDto,
) {
  return request<void>(`/api/app/tenant/${id}/subscription`, {
    method: 'PUT',
    data,
  });
}

export async function deleteTenant(id: string) {
  return request(`/api/multi-tenancy/tenants/${id}`, {
    method: 'DELETE',
  });
}

type TenantConnectionStringItem = {
  name: string;
  value?: string | null;
};

export type TenantConnectionStringManagement = {
  isManagementEnabled: boolean;
  useSharedDatabase: boolean;
  items: TenantConnectionStringItem[];
};

export async function getTenantConnectionStringManagement(id: string) {
  return request<TenantConnectionStringManagement>(
    `/api/app/tenant/${id}/connection-strings`,
    { method: 'GET' },
  );
}

export async function updateTenantConnectionStrings(
  id: string,
  data: {
    useSharedDatabase: boolean;
    items: { name: string; value?: string }[];
  },
) {
  return request(`/api/app/tenant/${id}/connection-strings`, {
    method: 'PUT',
    data,
  });
}

export async function getAvailableTenantDatabases() {
  return request<string[]>('/api/app/tenant/available-databases', {
    method: 'GET',
  });
}

export async function checkTenantConnectionString(
  id: string,
  connectionString: string,
) {
  return request<{ isValid: boolean; errorMessage?: string }>(
    `/api/app/tenant/${id}/check-connection-string`,
    { method: 'POST', data: { connectionString } },
  );
}

export function queryTenants(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<TenantDto>('/api/app/tenant/query', input, signal);
}
