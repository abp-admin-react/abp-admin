import { request } from "@umijs/max";

export async function getApiIdentityRoles(
  params: API.getApiIdentityRolesParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1IdentityRoleDto>("/api/identity/roles", {
    method: "GET",
    params: {
      ...params,
      ExtraProperties: undefined,
      ...params.ExtraProperties,
    },
    ...(options || {}),
  });
}

export async function postApiIdentityRoles(
  body: API.IdentityRoleCreateDto,
  options?: { [key: string]: any }
) {
  return request<API.IdentityRoleDto>("/api/identity/roles", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function getApiIdentityRolesId(
  params: API.getApiIdentityRolesIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.IdentityRoleDto>(`/api/identity/roles/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function putApiIdentityRolesId(
  params: API.putApiIdentityRolesIdParams,
  body: API.IdentityRoleUpdateDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.IdentityRoleDto>(`/api/identity/roles/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiIdentityRolesId(
  params: API.deleteApiIdentityRolesIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/identity/roles/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiIdentityRolesAll(options?: { [key: string]: any }) {
  return request<API.ListResultDto1IdentityRoleDto>("/api/identity/roles/all", {
    method: "GET",
    ...(options || {}),
  });
}
