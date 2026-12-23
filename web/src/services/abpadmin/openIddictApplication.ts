import { request } from "@umijs/max";

export async function getApiAppOpenIddictApplication(
  params: API.getApiAppOpenIddictApplicationParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1OpenIddictApplicationDto>(
    "/api/app/open-iddict-application",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function postApiAppOpenIddictApplication(
  body: API.CreateOpenIddictApplicationDto,
  options?: { [key: string]: any }
) {
  return request<API.OpenIddictApplicationDto>(
    "/api/app/open-iddict-application",
    {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
      },
      data: body,
      ...(options || {}),
    }
  );
}

export async function getApiAppOpenIddictApplicationId(
  params: API.getApiAppOpenIddictApplicationIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.OpenIddictApplicationDto>(
    `/api/app/open-iddict-application/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function putApiAppOpenIddictApplicationId(
  params: API.putApiAppOpenIddictApplicationIdParams,
  body: API.UpdateOpenIddictApplicationDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.OpenIddictApplicationDto>(
    `/api/app/open-iddict-application/${param0}`,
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

export async function deleteApiAppOpenIddictApplicationId(
  params: API.deleteApiAppOpenIddictApplicationIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/open-iddict-application/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

/** Client Credentials 代取 access token。四个条件前后端都判（缺一即拒）：
1. 当前用户有 GenerateAccessToken 权限（[Authorize] 保证）；
2. 应用是 Confidential；3. 已启用 Client Credentials flow；4. 请求的 scope 全部分配。
已存 secret 是哈希读不回来，所以 secret 必须由调用者输入；
HTTP 交换交给 AbpAdmin.OpenIddict.IOpenIddictTokenExchanger（走标准 /connect/token 端点）。 POST /api/app/open-iddict-application/${param0}/generate-access-token */
export async function postApiAppOpenIddictApplicationIdGenerateAccessToken(
  params: API.postApiAppOpenIddictApplicationIdGenerateAccessTokenParams,
  body: API.GenerateAccessTokenInput,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.GenerateAccessTokenResultDto>(
    `/api/app/open-iddict-application/${param0}/generate-access-token`,
    {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
      },
      params: { ...queryParams },
      data: body,
      ...(options || {}),
    }
  );
}

export async function getApiAppOpenIddictApplicationIdTokenLifetime(
  params: API.getApiAppOpenIddictApplicationIdTokenLifetimeParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.OpenIddictApplicationTokenLifetimeDto>(
    `/api/app/open-iddict-application/${param0}/token-lifetime`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function putApiAppOpenIddictApplicationIdTokenLifetime(
  params: API.putApiAppOpenIddictApplicationIdTokenLifetimeParams,
  body: API.UpdateOpenIddictApplicationTokenLifetimeDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.OpenIddictApplicationTokenLifetimeDto>(
    `/api/app/open-iddict-application/${param0}/token-lifetime`,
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
