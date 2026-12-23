import { request } from "@umijs/max";

export async function getApiAppSecurityLog(
  params: API.getApiAppSecurityLogParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1SecurityLogDto>("/api/app/security-log", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}
