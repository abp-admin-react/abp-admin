import { request } from "@umijs/max";

export async function getApiAppGdprRequest(
  params: API.getApiAppGdprRequestParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1GdprRequestDto>("/api/app/gdpr-request", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function postApiAppGdprRequest(options?: { [key: string]: any }) {
  return request<API.GdprRequestDto>("/api/app/gdpr-request", {
    method: "POST",
    ...(options || {}),
  });
}

export async function getApiAppGdprRequestDownloadTokenRequestId(
  params: API.getApiAppGdprRequestDownloadTokenRequestIdParams,
  options?: { [key: string]: any }
) {
  const { requestId: param0, ...queryParams } = params;
  return request<string>(`/api/app/gdpr-request/download-token/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function postApiAppGdprRequestIsNewRequestAllowed(options?: {
  [key: string]: any;
}) {
  return request<boolean>("/api/app/gdpr-request/is-new-request-allowed", {
    method: "POST",
    ...(options || {}),
  });
}
