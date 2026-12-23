import { request } from "@umijs/max";

export async function getApiAppOpenIddictScope(
  params: API.getApiAppOpenIddictScopeParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1OpenIddictScopeDto>(
    "/api/app/open-iddict-scope",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function postApiAppOpenIddictScope(
  body: API.CreateOpenIddictScopeDto,
  options?: { [key: string]: any }
) {
  return request<API.OpenIddictScopeDto>("/api/app/open-iddict-scope", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function putApiAppOpenIddictScopeId(
  params: API.putApiAppOpenIddictScopeIdParams,
  body: API.UpdateOpenIddictScopeDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.OpenIddictScopeDto>(
    `/api/app/open-iddict-scope/${param0}`,
    {
      method: "PUT",
      headers: {
        "Content-Type": "application/json",
      },
      params: { ...queryParams },
      data: body,
      ...(options || {}),
    }
  );
}

export async function deleteApiAppOpenIddictScopeId(
  params: API.deleteApiAppOpenIddictScopeIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/open-iddict-scope/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

/** 托管 scope（数据库记录）+ 5 个内置 scope（IsBuiltIn=true，不在 OpenIddictScopes 表）。 GET /api/app/open-iddict-scope/all */
export async function getApiAppOpenIddictScopeAll(options?: {
  [key: string]: any;
}) {
  return request<API.ListResultDto1OpenIddictScopeLookupDto>(
    "/api/app/open-iddict-scope/all",
    {
      method: "GET",
      ...(options || {}),
    }
  );
}
