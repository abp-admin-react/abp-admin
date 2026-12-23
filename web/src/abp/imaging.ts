import { request } from '@umijs/max';
import type { GridQuery } from './gridQuery';

export interface AvatarInfoDto {
  avatarUrl?: string | null;
}

export async function getMyAvatarInfo() {
  return request<AvatarInfoDto>('/api/app/profile-avatar/my-avatar-info', {
    method: 'GET',
  });
}

export async function uploadAvatar(file: File) {
  const formData = new FormData();
  formData.append('File', file);
  return request('/api/app/profile-avatar/upload', {
    method: 'POST',
    data: formData,
    requestType: 'form',
  });
}

export type FileListWithThumbnailsResult = {
  items: API.FileInfoDto[];
  totalCount: number;
  thumbnailUrls: Record<string, string>;
};

export async function queryFiles(
  fileContainerName: string,
  parentId: string | undefined,
  grid: GridQuery,
  signal: AbortSignal,
) {
  const result = await request<FileListWithThumbnailsResult>(
    '/api/app/file-thumbnail/query',
    {
      method: 'POST',
      data: { fileContainerName, parentId, grid },
      signal,
    },
  );
  return {
    totalCount: result.totalCount,
    items: result.items.map((file) => ({
      ...file,
      thumbnailUrl: file.id ? result.thumbnailUrls[file.id] : undefined,
    })),
  };
}
