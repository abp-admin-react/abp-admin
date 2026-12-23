import { request } from "@umijs/max";

export async function getApiAbpApplicationConfiguration(
  params: API.getApiAbpApplicationConfigurationParams,
  options?: { [key: string]: any }
) {
  return request<API.ApplicationConfigurationDto>(
    "/api/abp/application-configuration",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}
