import { request } from "@umijs/max";

export async function getApiAccountMyProfile(options?: { [key: string]: any }) {
  return request<API.ProfileDto>("/api/account/my-profile", {
    method: "GET",
    ...(options || {}),
  });
}

export async function putApiAccountMyProfile(
  body: API.UpdateProfileDto,
  options?: { [key: string]: any }
) {
  return request<API.ProfileDto>("/api/account/my-profile", {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiAccountMyProfileChangePassword(
  body: API.ChangePasswordInput,
  options?: { [key: string]: any }
) {
  return request<any>("/api/account/my-profile/change-password", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}
