import { request } from '@umijs/max';
import type { AbpApplicationConfiguration, FindTenantResult } from './types';

export async function getApplicationConfiguration(signal?: AbortSignal) {
  return request<AbpApplicationConfiguration>(
    '/api/abp/application-configuration',
    {
      method: 'GET',
      ...(signal && { signal }),
      params: { includeLocalizationResources: false },
      skipErrorHandler: true,
    },
  );
}

async function readAnonymousConfiguration<T>(url: string): Promise<T> {
  const response = await fetch(url, {
    credentials: 'omit',
    cache: 'no-store',
    signal: AbortSignal.timeout(10_000),
  });
  if (!response.ok) {
    throw new Error(`无法读取登录配置（HTTP ${response.status}）`);
  }
  return response.json();
}

export async function findTenantByName(name: string) {
  return readAnonymousConfiguration<FindTenantResult>(
    `/api/abp/multi-tenancy/tenants/by-name/${encodeURIComponent(name)}`,
  );
}
