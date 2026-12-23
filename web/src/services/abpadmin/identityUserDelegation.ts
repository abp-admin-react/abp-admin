import { request } from "@umijs/max";

export async function deleteApiAppIdentityUserDelegationId(
  params: API.deleteApiAppIdentityUserDelegationIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/identity-user-delegation/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function postApiAppIdentityUserDelegationIdStart(
  params: API.postApiAppIdentityUserDelegationIdStartParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.ImpersonationResultDto>(
    `/api/app/identity-user-delegation/${param0}/start`,
    {
      method: "POST",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function postApiAppIdentityUserDelegationDelegate(
  body: API.CreateUserDelegationInput,
  options?: { [key: string]: any }
) {
  return request<API.IdentityUserDelegationDto>(
    "/api/app/identity-user-delegation/delegate",
    {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
      },
      data: body,
      ...(options || {}),
    }
  );
}

export async function getApiAppIdentityUserDelegationDelegatedToMe(options?: {
  [key: string]: any;
}) {
  return request<API.IdentityUserDelegationDto[]>(
    "/api/app/identity-user-delegation/delegated-to-me",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}

export async function getApiAppIdentityUserDelegationDelegatedToOthers(options?: {
  [key: string]: any;
}) {
  return request<API.IdentityUserDelegationDto[]>(
    "/api/app/identity-user-delegation/delegated-to-others",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}
