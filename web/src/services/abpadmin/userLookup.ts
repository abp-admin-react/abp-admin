import { request } from "@umijs/max";

export async function getApiIdentityUsersLookupId(
  params: API.getApiIdentityUsersLookupIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.UserData>(`/api/identity/users/lookup/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiIdentityUsersLookupByUsernameUserName(
  params: API.getApiIdentityUsersLookupByUsernameUserNameParams,
  options?: { [key: string]: any }
) {
  const { userName: param0, ...queryParams } = params;
  return request<API.UserData>(
    `/api/identity/users/lookup/by-username/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function getApiIdentityUsersLookupCount(
  params: API.getApiIdentityUsersLookupCountParams,
  options?: { [key: string]: any }
) {
  return request<number>("/api/identity/users/lookup/count", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiIdentityUsersLookupSearch(
  params: API.getApiIdentityUsersLookupSearchParams,
  options?: { [key: string]: any }
) {
  return request<API.ListResultDto1UserData>(
    "/api/identity/users/lookup/search",
    {
      method: "GET",
      params: {
        ...params,
        ExtraProperties: undefined,
        ...params.ExtraProperties,
      },
      ...(options || {}),
    }
  );
}
