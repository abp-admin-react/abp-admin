import { request } from "@umijs/max";

export async function getApiAppFileShare(
  params: API.getApiAppFileShareParams,
  options?: { [key: string]: any }
) {
  return request<API.ListResultDto1FileShareLinkDto>("/api/app/file-share", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function postApiAppFileShare(
  body: API.CreateFileShareLinkInput,
  options?: { [key: string]: any }
) {
  return request<API.FileShareLinkDto>("/api/app/file-share", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiAppFileShareId(
  params: API.deleteApiAppFileShareIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/file-share/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppFileShareByTokenToken(
  params: API.getApiAppFileShareByTokenTokenParams,
  options?: { [key: string]: any }
) {
  const { token: param0, ...queryParams } = params;
  return request<any>(`/api/app/file-share/by-token/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}
