import { request } from "@umijs/max";

export async function getApiAppOperationLog(
  params: API.getApiAppOperationLogParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1OperationLogDto>("/api/app/operation-log", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}
