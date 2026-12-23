import { request } from "@umijs/max";

export async function getApiAppFileThumbnailId(
  params: API.getApiAppFileThumbnailIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<string>(`/api/app/file-thumbnail/${param0}`, {
    method: "GET",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiAppFileThumbnailWithThumbnails(
  params: API.getApiAppFileThumbnailWithThumbnailsParams,
  options?: { [key: string]: any }
) {
  return request<API.GetFileListWithThumbnailsOutput>(
    "/api/app/file-thumbnail/with-thumbnails",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}
