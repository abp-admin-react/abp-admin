import { request } from "@umijs/max";
import { uploadForm } from "../multipart";

export async function getApiFileManagementFile(
  params: API.getApiFileManagementFileParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1FileInfoDto>("/api/file-management/file", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function postApiFileManagementFile(
  body: {
    FileContainerName: string;
    FileType?: API.FileType;
    ParentId?: string;
    OwnerUserId?: string;
    GenerateUniqueFileName?: boolean;
    ExtraProperties?: Record<string, any>;
  },
  File?: File,
  options?: { [key: string]: any }
) {
  const formData = uploadForm(body, "File", File);

  return request<API.CreateFileOutput>("/api/file-management/file", {
    method: "POST",
    data: formData,
    requestType: "form",
    ...(options || {}),
  });
}

export async function getApiFileManagementFileId(
  params: API.getApiFileManagementFileIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.FileInfoDto>(`/api/file-management/file/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function deleteApiFileManagementFileId(
  params: API.deleteApiFileManagementFileIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/file-management/file/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiFileManagementFileIdDownload(
  params: API.getApiFileManagementFileIdDownloadParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/file-management/file/${param0}/download`, {
    method: "GET",
    params: {
      ...queryParams,
    },
    ...(options || {}),
  });
}

export async function getApiFileManagementFileIdDownloadInfo(
  params: API.getApiFileManagementFileIdDownloadInfoParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.FileDownloadInfoModel>(
    `/api/file-management/file/${param0}/download-info`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function getApiFileManagementFileIdDownloadWithBytes(
  params: API.getApiFileManagementFileIdDownloadWithBytesParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.FileDownloadOutput>(
    `/api/file-management/file/${param0}/download/with-bytes`,
    {
      method: "GET",
      params: {
        ...queryParams,
      },
      ...(options || {}),
    }
  );
}

export async function getApiFileManagementFileIdDownloadWithStream(
  params: API.getApiFileManagementFileIdDownloadWithStreamParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<string>(
    `/api/file-management/file/${param0}/download/with-stream`,
    {
      method: "GET",
      params: {
        ...queryParams,
      },
      ...(options || {}),
    }
  );
}

export async function putApiFileManagementFileIdInfo(
  params: API.putApiFileManagementFileIdInfoParams,
  body: API.UpdateFileInfoInput,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.FileInfoDto>(`/api/file-management/file/${param0}/info`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function putApiFileManagementFileIdMove(
  params: API.putApiFileManagementFileIdMoveParams,
  body: API.MoveFileInput,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.FileInfoDto>(`/api/file-management/file/${param0}/move`, {
    method: "PUT",
    headers: {
      "Content-Type": "application/json",
    },
    params: { ...queryParams },
    data: body,
    ...(options || {}),
  });
}

export async function getApiFileManagementFileByPath(
  params: API.getApiFileManagementFileByPathParams,
  options?: { [key: string]: any }
) {
  return request<API.GetFileByPathOutputDto>(
    "/api/file-management/file/by-path",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiFileManagementFileConfiguration(
  params: API.getApiFileManagementFileConfigurationParams,
  options?: { [key: string]: any }
) {
  return request<API.PublicFileContainerConfiguration>(
    "/api/file-management/file/configuration",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiFileManagementFileLocation(
  params: API.getApiFileManagementFileLocationParams,
  options?: { [key: string]: any }
) {
  return request<API.FileLocationDto>("/api/file-management/file/location", {
    method: "GET",
    params: {
      ...params,
    },
    ...(options || {}),
  });
}

export async function postApiFileManagementFileMany(
  body: {
    FileContainerName: string;
    FileType?: API.FileType;
    ParentId?: string;
    OwnerUserId?: string;
    GenerateUniqueFileName?: boolean;
    ExtraProperties?: Record<string, any>;
  },
  Files?: File[],
  options?: { [key: string]: any }
) {
  const formData = uploadForm(body, "Files", Files);

  return request<API.CreateManyFileOutput>("/api/file-management/file/many", {
    method: "POST",
    data: formData,
    requestType: "form",
    ...(options || {}),
  });
}

export async function postApiFileManagementFileManyWithBytes(
  body: API.CreateManyFileInput,
  options?: { [key: string]: any }
) {
  return request<API.CreateManyFileOutput>(
    "/api/file-management/file/many/with-bytes",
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

export async function postApiFileManagementFileManyWithStream(
  params: API.postApiFileManagementFileManyWithStreamParams,
  body: object,
  FileContents?: File[],
  options?: { [key: string]: any }
) {
  const formData = uploadForm(body, "FileContents", FileContents);

  return request<API.CreateManyFileOutput>(
    "/api/file-management/file/many/with-stream",
    {
      method: "POST",
      params: {
        ...params,
        ExtraProperties: undefined,
        ...params.ExtraProperties,
      },
      data: formData,
      requestType: "form",
      ...(options || {}),
    }
  );
}

export async function postApiFileManagementFileWithBytes(
  body: API.CreateFileInput,
  options?: { [key: string]: any }
) {
  return request<API.CreateFileOutput>("/api/file-management/file/with-bytes", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiFileManagementFileWithStream(
  params: API.postApiFileManagementFileWithStreamParams,
  body: object,
  Content?: File,
  options?: { [key: string]: any }
) {
  const formData = uploadForm(body, "Content", Content);

  return request<API.CreateFileOutput>(
    "/api/file-management/file/with-stream",
    {
      method: "POST",
      params: {
        ...params,
        ExtraProperties: undefined,
        ...params.ExtraProperties,
      },
      data: formData,
      requestType: "form",
      ...(options || {}),
    }
  );
}
