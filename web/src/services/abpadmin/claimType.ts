import { request } from "@umijs/max";

export async function getApiAppClaimType(
  params: API.getApiAppClaimTypeParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1ClaimTypeDto>("/api/app/claim-type", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function postApiAppClaimType(
  body: API.CreateClaimTypeDto,
  options?: { [key: string]: any }
) {
  return request<API.ClaimTypeDto>("/api/app/claim-type", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function putApiAppClaimTypeId(
  params: API.putApiAppClaimTypeIdParams,
  body: API.UpdateClaimTypeDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.ClaimTypeDto>(`/api/app/claim-type/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiAppClaimTypeId(
  params: API.deleteApiAppClaimTypeIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/claim-type/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppClaimTypeLookup(options?: {
  [key: string]: any;
}) {
  return request<API.ClaimTypeDto[]>("/api/app/claim-type/lookup", {
    method: "GET",
    ...(options || {}),
  });
}
