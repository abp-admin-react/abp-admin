import { request } from "@umijs/max";

export async function getApiAppIdentityUserAdminOpenApiExport(
  params: API.getApiAppIdentityUserAdmin_openAPI_exportParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/identity-user-admin/export", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiAppIdentityUserAdminExportFileId(
  params: API.getApiAppIdentityUserAdminExportFileIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/identity-user-admin/export-file/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppIdentityUserAdminImportFailureReportId(
  params: API.getApiAppIdentityUserAdminImportFailureReportIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(
    `/api/app/identity-user-admin/import-failure-report/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function getApiAppIdentityUserAdminImportTemplate(options?: {
  [key: string]: any;
}) {
  return request<any>("/api/app/identity-user-admin/import-template", {
    method: "GET",
    ...(options || {}),
  });
}
