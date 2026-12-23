import { request } from "@umijs/max";

export async function getApiSettingManagementEmailing(options?: {
  [key: string]: any;
}) {
  return request<API.EmailSettingsDto>("/api/setting-management/emailing", {
    method: "GET",
    ...(options || {}),
  });
}

export async function postApiSettingManagementEmailing(
  body: API.UpdateEmailSettingsDto,
  options?: { [key: string]: any }
) {
  return request<any>("/api/setting-management/emailing", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiSettingManagementEmailingSendTestEmail(
  body: API.SendTestEmailInput,
  options?: { [key: string]: any }
) {
  return request<any>("/api/setting-management/emailing/send-test-email", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}
