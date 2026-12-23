import { request } from "@umijs/max";

export async function getApiAppCacheMonitorInfo(options?: {
  [key: string]: any;
}) {
  return request<API.CacheMonitorInfoDto>("/api/app/cache-monitor/info", {
    method: "GET",
    ...(options || {}),
  });
}

export async function deleteApiAppCacheMonitorKey(
  params: API.deleteApiAppCacheMonitorKeyParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/cache-monitor/key", {
    method: "DELETE",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiAppCacheMonitorKeys(
  params: API.getApiAppCacheMonitorKeysParams,
  options?: { [key: string]: any }
) {
  return request<API.CacheKeyListResultDto>("/api/app/cache-monitor/keys", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiAppCacheMonitorValue(
  params: API.getApiAppCacheMonitorValueParams,
  options?: { [key: string]: any }
) {
  return request<API.CacheValueDto>("/api/app/cache-monitor/value", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}
