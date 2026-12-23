import { request } from "@umijs/max";

export async function getApiIdentityUsers(
  params: API.getApiIdentityUsersParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1IdentityUserDto>("/api/identity/users", {
    method: "GET",
    params: {
      ...params,
      ExtraProperties: undefined,
      ...params.ExtraProperties,
    },
    ...(options || {}),
  });
}

export async function postApiIdentityUsers(
  body: API.IdentityUserCreateDto,
  options?: { [key: string]: any }
) {
  return request<API.IdentityUserDto>("/api/identity/users", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function getApiIdentityUsersId(
  params: API.getApiIdentityUsersIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.IdentityUserDto>(`/api/identity/users/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function putApiIdentityUsersId(
  params: API.putApiIdentityUsersIdParams,
  body: API.IdentityUserUpdateDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.IdentityUserDto>(`/api/identity/users/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiIdentityUsersId(
  params: API.deleteApiIdentityUsersIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/identity/users/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiIdentityUsersIdRoles(
  params: API.getApiIdentityUsersIdRolesParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.ListResultDto1IdentityRoleDto>(
    `/api/identity/users/${param0}/roles`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function putApiIdentityUsersIdRoles(
  params: API.putApiIdentityUsersIdRolesParams,
  body: API.IdentityUserUpdateRolesDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/identity/users/${param0}/roles`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function getApiIdentityUsersAssignableRoles(options?: {
  [key: string]: any;
}) {
  return request<API.ListResultDto1IdentityRoleDto>(
    "/api/identity/users/assignable-roles",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}

export async function getApiIdentityUsersByEmailEmail(
  params: API.getApiIdentityUsersByEmailEmailParams,
  options?: { [key: string]: any }
) {
  const { email: param0, ...queryParams } = params;
  return request<API.IdentityUserDto>(
    `/api/identity/users/by-email/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function getApiIdentityUsersByIdId(
  params: API.getApiIdentityUsersByIdIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.IdentityUserDto>(`/api/identity/users/by-id/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiIdentityUsersByUsernameUserName(
  params: API.getApiIdentityUsersByUsernameUserNameParams,
  options?: { [key: string]: any }
) {
  const { userName: param0, ...queryParams } = params;
  return request<API.IdentityUserDto>(
    `/api/identity/users/by-username/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}
