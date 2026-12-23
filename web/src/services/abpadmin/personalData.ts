import { request } from "@umijs/max";

export async function getApiAppPersonalData(options?: { [key: string]: any }) {
  return request<API.PersonalDataDto>("/api/app/personal-data", {
    method: "GET",
    ...(options || {}),
  });
}
