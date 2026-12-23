import { request } from "@umijs/max";

export async function getApiAppAccountPasskey(options?: {
  [key: string]: any;
}) {
  return request<API.ListResultDto1UserPasskeyDto>("/api/app/account-passkey", {
    method: "GET",
    ...(options || {}),
  });
}

export async function deleteApiAppAccountPasskey(
  params: API.deleteApiAppAccountPasskeyParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/account-passkey", {
    method: "DELETE",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiAppAccountPasskeyAssertionOptions(options?: {
  [key: string]: any;
}) {
  return request<API.PasskeyJsonDto>(
    "/api/app/account-passkey/assertion-options",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}

export async function getApiAppAccountPasskeyCreationOptions(options?: {
  [key: string]: any;
}) {
  return request<API.PasskeyJsonDto>(
    "/api/app/account-passkey/creation-options",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}

export async function postApiAppAccountPasskeyRegister(
  body: API.PasskeyCredentialInput,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/account-passkey/register", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}
