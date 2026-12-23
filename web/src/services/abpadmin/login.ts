import { request } from "@umijs/max";

export async function postApiAccountCheckPassword(
  body: API.UserLoginInfo,
  options?: { [key: string]: any }
) {
  return request<API.AbpLoginResult>("/api/account/check-password", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiAccountLogin(
  body: API.UserLoginInfo,
  options?: { [key: string]: any }
) {
  return request<API.AbpLoginResult>("/api/account/login", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function getApiAccountLogout(options?: { [key: string]: any }) {
  return request<any>("/api/account/logout", {
    method: "GET",
    ...(options || {}),
  });
}
