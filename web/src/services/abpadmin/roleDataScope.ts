import { request } from "@umijs/max";

export async function getApiAppRoleDataScope(
  params: API.getApiAppRoleDataScopeParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1RoleDataScopeDto>(
    "/api/app/role-data-scope",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function postApiAppRoleDataScope(
  body: API.CreateUpdateRoleDataScopeDto,
  options?: { [key: string]: any }
) {
  return request<API.RoleDataScopeDto>("/api/app/role-data-scope", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function getApiAppRoleDataScopeId(
  params: API.getApiAppRoleDataScopeIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.RoleDataScopeDto>(`/api/app/role-data-scope/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function putApiAppRoleDataScopeId(
  params: API.putApiAppRoleDataScopeIdParams,
  body: API.CreateUpdateRoleDataScopeDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.RoleDataScopeDto>(`/api/app/role-data-scope/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiAppRoleDataScopeId(
  params: API.deleteApiAppRoleDataScopeIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/role-data-scope/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppRoleDataScopeByRoleName(
  params: API.getApiAppRoleDataScopeByRoleNameParams,
  options?: { [key: string]: any }
) {
  return request<API.RoleDataScopeDto>(
    "/api/app/role-data-scope/by-role-name",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}
