import { request } from "@umijs/max";

export async function getApiNotificationServiceNotificationInfo(
  params: API.getApiNotificationServiceNotificationInfoParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1NotificationInfoDto>(
    "/api/notification-service/notification-info",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiNotificationServiceNotificationInfoId(
  params: API.getApiNotificationServiceNotificationInfoIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.NotificationInfoDto>(
    `/api/notification-service/notification-info/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}
