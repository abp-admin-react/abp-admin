import { request } from "@umijs/max";

export async function getApiAppAccountSecurityAuthenticatorStatus(options?: {
  [key: string]: any;
}) {
  return request<API.AuthenticatorStatusDto>(
    "/api/app/account-security/authenticator-status",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}

export async function postApiAppAccountSecurityDisableAuthenticator(
  body: API.DisableAuthenticatorInput,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/account-security/disable-authenticator", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiAppAccountSecurityEnableAuthenticator(
  body: API.EnableAuthenticatorInput,
  options?: { [key: string]: any }
) {
  return request<API.AuthenticatorRecoveryCodesDto>(
    "/api/app/account-security/enable-authenticator",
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

export async function deleteApiAppAccountSecurityLogin(
  params: API.deleteApiAppAccountSecurityLoginParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/account-security/login", {
    method: "DELETE",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiAppAccountSecurityLogins(options?: {
  [key: string]: any;
}) {
  return request<API.UserLoginDto[]>("/api/app/account-security/logins", {
    method: "GET",
    ...(options || {}),
  });
}

export async function postApiAppAccountSecurityResetAuthenticatorKey(options?: {
  [key: string]: any;
}) {
  return request<API.AuthenticatorKeyDto>(
    "/api/app/account-security/reset-authenticator-key",
    {
      method: "POST",
      ...(options || {}),
    }
  );
}
