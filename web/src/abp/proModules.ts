import { request } from '@umijs/max';
import {
  getApiAppAuditLogId,
  postApiAppAuditLogIdMarkHandled,
  postApiAppAuditLogIdUnmarkHandled,
} from '@/services/abpadmin/auditLog';
import { type GridQuery, postGridQuery } from './gridQuery';

export async function getAuditLog(id: string, signal?: AbortSignal) {
  return getApiAppAuditLogId({ id }, { signal });
}

export async function markAuditLogHandled(id: string, note?: string) {
  return postApiAppAuditLogIdMarkHandled({ id }, { note });
}

export async function unmarkAuditLogHandled(id: string) {
  return postApiAppAuditLogIdUnmarkHandled({ id });
}

export async function exportAuditLogs(params: {
  grid?: GridQuery;
  httpMethod?: string;
  url?: string;
  userName?: string;
  startTime?: string;
  endTime?: string;
  hasException?: boolean;
  correlationId?: string;
  unhandledErrorOnly?: boolean;
}): Promise<{ isQueued: false; blob: Blob } | { isQueued: true }> {
  const queryParams = Object.fromEntries(
    Object.entries({
      Grid: params.grid,
      HttpMethod: params.httpMethod,
      Url: params.url,
      UserName: params.userName,
      StartTime: params.startTime,
      EndTime: params.endTime,
      HasException: params.hasException,
      CorrelationId: params.correlationId,
      UnhandledErrorOnly: params.unhandledErrorOnly,
    }).filter(([_, v]) => v !== undefined && v !== null && v !== ''),
  );

  try {
    const res = await request<Blob>(
      params.grid
        ? '/api/app/audit-log/export-query'
        : '/api/app/audit-log/export',
      {
        ...(params.grid
          ? { method: 'POST', data: params.grid }
          : { method: 'GET', params: queryParams }),
        responseType: 'blob',
        getResponse: true,
        skipErrorHandler: true,
      },
    );
    const headers = res.headers as
      | (Record<string, any> & { get?: (name: string) => string | undefined })
      | undefined;
    const contentType = String(
      headers?.get?.('content-type') ?? headers?.['content-type'] ?? '',
    );
    if (contentType.includes('application/vnd.openxmlformats')) {
      return { isQueued: false, blob: res.data as Blob };
    }
  } catch (error: any) {
    if (error?.response?.status !== 400) {
      throw error;
    }
  }

  await request('/api/app/audit-log/enqueue-export', {
    method: 'POST',
    data: queryParams,
  });
  return { isQueued: true };
}

export type EntityRestoreResult = {
  entityChangeId: string;
  entityTypeFullName: string;
  entityId: string;
  restoredProperties: string[];
  skippedProperties: { propertyName: string; reason: string }[];
};

export async function restoreEntityChange(params: {
  entityChangeId: string;
  entityId: string;
  entityTypeFullName: string;
}): Promise<EntityRestoreResult> {
  return request<EntityRestoreResult>(
    '/api/app/audit-log/restore-entity-change',
    {
      method: 'POST',
      data: {
        EntityChangeId: params.entityChangeId,
        EntityId: params.entityId,
        EntityTypeFullName: params.entityTypeFullName,
      },
    },
  );
}

type AuditLogErrorRateDto = {
  totalCount: number;
  errorCount: number;
  errorRate: number;
  dataPoints: {
    date: string;
    totalCount: number;
    errorCount: number;
    errorRate: number;
  }[];
};

export async function getAuditLogErrorRate() {
  return request<AuditLogErrorRateDto>('/api/app/audit-log/error-rate', {
    method: 'GET',
    skipErrorHandler: true,
  });
}

export async function getAllEditions() {
  return request<{ items: { id: string; displayName: string }[] }>(
    '/api/app/edition/lookup',
    { method: 'GET' },
  );
}

export async function createEdition(data: { displayName: string }) {
  return request('/api/app/edition', { method: 'POST', data });
}

export async function updateEdition(id: string, data: { displayName: string }) {
  return request(`/api/app/edition/${id}`, { method: 'PUT', data });
}

export async function deleteEdition(
  id: string,
  moveTenantsToEditionId?: string,
) {
  return request(`/api/app/edition/${id}`, {
    method: 'DELETE',
    params: moveTenantsToEditionId
      ? { MoveTenantsToEditionId: moveTenantsToEditionId }
      : {},
  });
}

export async function getEditionTenantCount(id: string) {
  return request<number>(`/api/app/edition/${id}/tenant-count`, {
    method: 'GET',
  });
}

export type BackgroundJobDto = {
  id: string;
  applicationName: string | null;
  jobName: string;
  jobArgs: string;
  tryCount: number;
  creationTime: string;
  nextTryTime: string;
  lastTryTime: string | null;
  isAbandoned: boolean;
  completionTime: string | null;
  priority: number;
};

export async function abandonBackgroundJob(id: string) {
  return request(`/api/app/background-job/${id}/abandon`, { method: 'POST' });
}

export async function retryBackgroundJob(id: string) {
  return request(`/api/app/background-job/${id}/retry`, { method: 'POST' });
}

export async function deleteBackgroundJob(id: string) {
  return request(`/api/app/background-job/${id}`, { method: 'DELETE' });
}

export type ServerMonitorDto = {
  machineName: string;
  osDescription: string;
  osArchitecture: string;
  processArchitecture: string;
  processorCount: number;
  dotNetVersion: string;
  processStartTimeUtc: string;
  uptimeSeconds: number;
  processCpuUsagePercent?: number | null;
  workingSetBytes: number;
  privateMemoryBytes: number;
  gcHeapSizeBytes: number;
  gcTotalMemoryLimitBytes: number;
  isServerGc: boolean;
  gen0Collections: number;
  gen1Collections: number;
  gen2Collections: number;
  threadCount: number;
  threadPoolAvailableWorkerThreads: number;
  threadPoolMinWorkerThreads: number;
  disks: {
    name: string;
    driveFormat: string;
    totalBytes: number;
    freeBytes: number;
  }[];
};

export async function getServerMonitor() {
  return request<ServerMonitorDto>('/api/app/server-monitor', {
    method: 'GET',
  });
}

export type CacheMonitorInfoDto = {
  backend: 'redis' | 'memory';
  keyPrefix: string;
  totalKeys?: number;
  redisVersion?: string;
  usedMemoryBytes?: number;
  maxMemoryBytes?: number;
  connectionError?: string;
  infoError?: string;
};

export async function getCacheMonitorInfo() {
  return request<CacheMonitorInfoDto>('/api/app/cache-monitor/info', {
    method: 'GET',
  });
}

export type CacheKeyDto = {
  key: string;
  type: string;
  sizeBytes?: number;
  ttlSeconds?: number | null;
};

export async function getCacheValue(key: string) {
  return request<{
    key: string;
    type: string;
    ttlSeconds?: number | null;
    content: string;
    truncated: boolean;
    dataField?: string | null;
  }>('/api/app/cache-monitor/value', {
    method: 'GET',
    params: { key },
  });
}

export async function deleteCacheKey(key: string) {
  return request('/api/app/cache-monitor/key', {
    method: 'DELETE',
    params: { key },
  });
}

export type CacheSetValueInput = {
  key: string;
  value: string;
  absoluteExpirationSeconds?: number;
  slidingExpirationSeconds?: number;
};

export async function updateCacheValue(input: CacheSetValueInput) {
  return request('/api/app/cache-monitor/set-value', {
    method: 'POST',
    data: input,
  });
}

export async function refreshCacheKey(input: {
  key: string;
  absoluteExpirationSeconds?: number;
  slidingExpirationSeconds?: number;
}) {
  return request('/api/app/cache-monitor/refresh', {
    method: 'POST',
    data: input,
  });
}

export function queryBackgroundJobs(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<BackgroundJobDto>(
    '/api/app/background-job/query',
    input,
    signal,
  );
}

export function queryCacheKeys(
  prefix: string,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<CacheKeyDto>(
    `/api/app/cache-monitor/query?prefix=${encodeURIComponent(prefix)}`,
    input,
    signal,
  );
}

export function queryEditions(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<{ id: string; displayName: string }>(
    '/api/app/edition/query',
    input,
    signal,
  );
}

export function queryAuditLogs(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<API.AuditLogDto>(
    '/api/app/audit-log/query',
    input,
    signal,
  );
}

export interface EntityHistoryRow {
  id: string;
  changeTime: string;
  changeType: number;
  userName?: string;
  propertyChanges: {
    propertyName?: string;
    originalValue?: string;
    newValue?: string;
  }[];
}

export function queryEntityHistory(
  entityTypeFullName: string,
  entityId: string,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<EntityHistoryRow>(
    `/api/app/audit-log/query-history?${new URLSearchParams({ entityTypeFullName, entityId })}`,
    input,
    signal,
  );
}
