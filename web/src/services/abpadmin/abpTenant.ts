import { request } from "@umijs/max";

export async function getApiAbpMultiTenancyTenantsByIdId(
  params: API.getApiAbpMultiTenancyTenantsByIdIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.FindTenantResultDto>(
    `/api/abp/multi-tenancy/tenants/by-id/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function getApiAbpMultiTenancyTenantsByNameName(
  params: API.getApiAbpMultiTenancyTenantsByNameNameParams,
  options?: { [key: string]: any }
) {
  const { name: param0, ...queryParams } = params;
  return request<API.FindTenantResultDto>(
    `/api/abp/multi-tenancy/tenants/by-name/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}
