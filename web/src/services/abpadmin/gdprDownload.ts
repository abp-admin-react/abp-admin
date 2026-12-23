import { request } from "@umijs/max";

export async function getApiAppGdprRequestDownload(
  params: API.getApiAppGdprRequestDownloadParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/gdpr-request/download", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}
