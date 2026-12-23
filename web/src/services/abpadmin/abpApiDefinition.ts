import { request } from "@umijs/max";

export async function getApiAbpApiDefinition(
  params: API.getApiAbpApiDefinitionParams,
  options?: { [key: string]: any }
) {
  return request<API.ApplicationApiDescriptionModel>(
    "/api/abp/api-definition",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}
