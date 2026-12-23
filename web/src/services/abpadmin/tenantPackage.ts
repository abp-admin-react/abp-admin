import { request } from "@umijs/max";

export async function getApiAppTenantPackage(
  params: API.getApiAppTenantPackageParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1TenantPackageDto>(
    "/api/app/tenant-package",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function postApiAppTenantPackage(
  body: API.TenantPackageCreateDto,
  options?: { [key: string]: any }
) {
  return request<API.TenantPackageDto>("/api/app/tenant-package", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function getApiAppTenantPackageId(
  params: API.getApiAppTenantPackageIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.TenantPackageDto>(`/api/app/tenant-package/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function putApiAppTenantPackageId(
  params: API.putApiAppTenantPackageIdParams,
  body: API.TenantPackageUpdateDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.TenantPackageDto>(`/api/app/tenant-package/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiAppTenantPackageId(
  params: API.deleteApiAppTenantPackageIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/tenant-package/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppTenantPackageIdMenuSelection(
  params: API.getApiAppTenantPackageIdMenuSelectionParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.TenantPackageMenuSelectionDto>(
    `/api/app/tenant-package/${param0}/menu-selection`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function putApiAppTenantPackageIdMenuSelection(
  params: API.putApiAppTenantPackageIdMenuSelectionParams,
  body: API.UpdateTenantPackageMenusDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/tenant-package/${param0}/menu-selection`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}
