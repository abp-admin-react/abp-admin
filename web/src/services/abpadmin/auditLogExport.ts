import { request } from "@umijs/max";

export async function getApiAppAuditLogOpenApiExport(
  params: API.getApiAppAuditLog_openAPI_exportParams,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/audit-log/export", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function getApiAppAuditLogExportFileId(
  params: API.getApiAppAuditLogExportFileIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/app/audit-log/export-file/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}
