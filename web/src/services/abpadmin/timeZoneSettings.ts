import { request } from "@umijs/max";

export async function getApiSettingManagementTimezone(options?: {
  [key: string]: any;
}) {
  return request<string>("/api/setting-management/timezone", {
    method: "GET",
    ...(options || {}),
  });
}

export async function postApiSettingManagementTimezone(
  params: API.postApiSettingManagementTimezoneParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/setting-management/timezone", {
    method: "POST",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiSettingManagementTimezoneTimezones(options?: {
  [key: string]: any;
}) {
  return request<API.NameValue[]>(
    "/api/setting-management/timezone/timezones",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}
