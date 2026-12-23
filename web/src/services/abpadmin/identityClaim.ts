import { request } from "@umijs/max";

export async function getApiAppIdentityClaimRoleClaimsRoleId(
  params: API.getApiAppIdentityClaimRoleClaimsRoleIdParams,
  options?: { [key: string]: any }
) {
  const { roleId: param0, ...queryParams } = params;
  return request<API.ClaimValueDto[]>(
    `/api/app/identity-claim/role-claims/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function putApiAppIdentityClaimRoleClaimsRoleId(
  params: API.putApiAppIdentityClaimRoleClaimsRoleIdParams,
  body: API.ClaimValueDto[],
  options?: { [key: string]: any }
) {
  const { roleId: param0, ...queryParams } = params;
  return request<any>(`/api/app/identity-claim/role-claims/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function getApiAppIdentityClaimUserClaimsUserId(
  params: API.getApiAppIdentityClaimUserClaimsUserIdParams,
  options?: { [key: string]: any }
) {
  const { userId: param0, ...queryParams } = params;
  return request<API.ClaimValueDto[]>(
    `/api/app/identity-claim/user-claims/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function putApiAppIdentityClaimUserClaimsUserId(
  params: API.putApiAppIdentityClaimUserClaimsUserIdParams,
  body: API.ClaimValueDto[],
  options?: { [key: string]: any }
) {
  const { userId: param0, ...queryParams } = params;
  return request<any>(`/api/app/identity-claim/user-claims/${param0}`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}
