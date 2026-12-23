import { request } from '@umijs/max';

export const FILE_CONTAINER_NAME = 'admin';

export const FileType = {
  Directory: 1,
  RegularFile: 2,
} as const satisfies Record<string, API.FileType>;

type FileListParams = {
  parentId?: string;
  directoryOnly?: boolean;
  filter?: string;
  sorting?: string;
  skipCount?: number;
  maxResultCount?: number;
};

export async function getFileList(params: FileListParams) {
  return request<API.PagedResultDto1FileInfoDto>('/api/file-management/file', {
    method: 'GET',
    params: {
      FileContainerName: FILE_CONTAINER_NAME,
      ParentId: params.parentId,
      DirectoryOnly: params.directoryOnly,
      Filter: params.filter,
      Sorting: params.sorting,
      SkipCount: params.skipCount,
      MaxResultCount: params.maxResultCount,
    },
  });
}

export async function getFileConfiguration() {
  return request<API.PublicFileContainerConfiguration>(
    '/api/file-management/file/configuration',
    {
      method: 'GET',
      params: { fileContainerName: FILE_CONTAINER_NAME },
    },
  );
}

export async function uploadFile(file: File, parentId?: string) {
  const formData = new FormData();
  formData.append('FileContainerName', FILE_CONTAINER_NAME);
  formData.append('FileType', String(FileType.RegularFile));
  formData.append('GenerateUniqueFileName', 'false');
  if (parentId !== undefined) {
    formData.append('ParentId', parentId);
  }
  formData.append('File', file);
  return request<API.CreateFileOutput>('/api/file-management/file', {
    method: 'POST',
    data: formData,
    requestType: 'form',
  });
}

export async function createDirectory(name: string, parentId?: string) {
  return request<API.CreateFileOutput>(
    '/api/file-management/file/with-bytes',
    {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
      },
      data: {
        fileContainerName: FILE_CONTAINER_NAME,
        parentId,
        fileName: name,
        fileType: FileType.Directory,
      } satisfies API.CreateFileInput,
    },
  );
}

export async function getDownloadInfo(id: string) {
  return request<API.FileDownloadInfoModel>(
    `/api/file-management/file/${id}/download-info`,
    { method: 'GET' },
  );
}

export async function renameFile(id: string, fileName: string) {
  return request<API.FileInfoDto>(`/api/file-management/file/${id}/info`, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
    },
    data: { fileName } satisfies API.UpdateFileInfoInput,
  });
}

export async function moveFile(
  id: string,
  newParentId: string | undefined,
  newFileName: string,
) {
  return request<API.FileInfoDto>(`/api/file-management/file/${id}/move`, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
    },
    data: { newParentId, newFileName } satisfies API.MoveFileInput,
  });
}

export async function deleteFile(id: string) {
  return request<any>(`/api/file-management/file/${id}`, {
    method: 'DELETE',
  });
}
