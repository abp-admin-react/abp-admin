import { request } from "@umijs/max";

export async function getApiPermissionManagementPermissions(
  params: API.getApiPermissionManagementPermissionsParams,
  options?: { [key: string]: any }
) {
  return request<API.GetPermissionListResultDto>(
    "/api/permission-management/permissions",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function putApiPermissionManagementPermissions(
  params: API.putApiPermissionManagementPermissionsParams,
  body: API.UpdatePermissionsDto,
  options?: { [key: string]: any }
) {
  return request<any>("/api/permission-management/permissions", {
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

export async function getApiPermissionManagementPermissionsByGroup(
  params: API.getApiPermissionManagementPermissionsByGroupParams,
  options?: { [key: string]: any }
) {
  return request<API.GetPermissionListResultDto>(
    "/api/permission-management/permissions/by-group",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiPermissionManagementPermissionsResource(
  params: API.getApiPermissionManagementPermissionsResourceParams,
  options?: { [key: string]: any }
) {
  return request<API.GetResourcePermissionListResultDto>(
    "/api/permission-management/permissions/resource",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function putApiPermissionManagementPermissionsResource(
  params: API.putApiPermissionManagementPermissionsResourceParams,
  body: API.UpdateResourcePermissionsDto,
  options?: { [key: string]: any }
) {
  return request<any>("/api/permission-management/permissions/resource", {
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

export async function deleteApiPermissionManagementPermissionsResource(
  params: API.deleteApiPermissionManagementPermissionsResourceParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/permission-management/permissions/resource", {
    method: "DELETE",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiPermissionManagementPermissionsResourceDefinitions(
  params: API.getApiPermissionManagementPermissionsResourceDefinitionsParams,
  options?: { [key: string]: any }
) {
  return request<API.GetResourcePermissionDefinitionListResultDto>(
    "/api/permission-management/permissions/resource-definitions",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiPermissionManagementPermissionsResourceProviderKeyLookupServices(
  params: API.getApiPermissionManagementPermissionsResourceProviderKeyLookupServicesParams,
  options?: { [key: string]: any }
) {
  return request<API.GetResourceProviderListResultDto>(
    "/api/permission-management/permissions/resource-provider-key-lookup-services",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiPermissionManagementPermissionsResourceByProvider(
  params: API.getApiPermissionManagementPermissionsResourceByProviderParams,
  options?: { [key: string]: any }
) {
  return request<API.GetResourcePermissionWithProviderListResultDto>(
    "/api/permission-management/permissions/resource/by-provider",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiPermissionManagementPermissionsSearchResourceProviderKeys(
  params: API.getApiPermissionManagementPermissionsSearchResourceProviderKeysParams,
  options?: { [key: string]: any }
) {
  return request<API.SearchProviderKeyListResultDto>(
    "/api/permission-management/permissions/search-resource-provider-keys",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}
