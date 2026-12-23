import { request } from "@umijs/max";

export async function getApiAbpApplicationLocalization(
  params: API.getApiAbpApplicationLocalizationParams,
  options?: { [key: string]: any }
) {
  return request<API.ApplicationLocalizationDto>(
    "/api/abp/application-localization",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}
