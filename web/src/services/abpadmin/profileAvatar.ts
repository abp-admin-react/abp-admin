import { request } from "@umijs/max";
import { uploadForm } from "../multipart";

export async function deleteApiAppProfileAvatar(options?: {
  [key: string]: any;
}) {
  return request<any>("/api/app/profile-avatar", {
    method: "DELETE",
    ...(options || {}),
  });
}

export async function getApiAppProfileAvatarId(
  params: API.getApiAppProfileAvatarIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<string>(`/api/app/profile-avatar/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppProfileAvatarMyAvatarInfo(options?: {
  [key: string]: any;
}) {
  return request<API.AvatarInfoDto>("/api/app/profile-avatar/my-avatar-info", {
    method: "GET",
    ...(options || {}),
  });
}

export async function postApiAppProfileAvatarUpload(
  body: object,
  File?: File,
  options?: { [key: string]: any }
) {
  const formData = uploadForm(body, "File", File);

  return request<any>("/api/app/profile-avatar/upload", {
    method: "POST",
    data: formData,
    requestType: "form",
    ...(options || {}),
  });
}
