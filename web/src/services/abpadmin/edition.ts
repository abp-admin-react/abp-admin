import { request } from "@umijs/max";

export async function getApiAppEdition(
  params: API.getApiAppEditionParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1EditionDto>("/api/app/edition", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function postApiAppEdition(
  body: API.CreateEditionDto,
  options?: { [key: string]: any }
) {
  return request<API.EditionDto>("/api/app/edition", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function putApiAppEditionId(
  params: API.putApiAppEditionIdParams,
  body: API.UpdateEditionDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.EditionDto>(`/api/app/edition/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiAppEditionId(
  params: API.deleteApiAppEditionIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/edition/${param0}`, {
    method: "DELETE",
    params: {
      ...queryParams,
    },
    ...(options || {}),
  });
}

export async function getApiAppEditionIdTenantCount(
  params: API.getApiAppEditionIdTenantCountParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<number>(`/api/app/edition/${param0}/tenant-count`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppEditionLookup(options?: { [key: string]: any }) {
  return request<API.ListResultDto1EditionDto>("/api/app/edition/lookup", {
    method: "GET",
    ...(options || {}),
  });
}

export async function postApiAppEditionSetTenantEdition(
  params: API.postApiAppEditionSetTenantEditionParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/edition/set-tenant-edition", {
    method: "POST",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}
