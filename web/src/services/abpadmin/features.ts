import { request } from "@umijs/max";

export async function getApiFeatureManagementFeatures(
  params: API.getApiFeatureManagementFeaturesParams,
  options?: { [key: string]: any }
) {
  return request<API.GetFeatureListResultDto>(
    "/api/feature-management/features",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function putApiFeatureManagementFeatures(
  params: API.putApiFeatureManagementFeaturesParams,
  body: API.UpdateFeaturesDto,
  options?: { [key: string]: any }
) {
  return request<any>("/api/feature-management/features", {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: {
      ...params,
    },
    data: body,
    ...(options || {}),
  });
}

export async function deleteApiFeatureManagementFeatures(
  params: API.deleteApiFeatureManagementFeaturesParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/feature-management/features", {
    method: "DELETE",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}
