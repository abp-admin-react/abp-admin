import { request } from "@umijs/max";

export async function getApiNotificationServiceNotification(
  params: API.getApiNotificationServiceNotificationParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1NotificationDto>(
    "/api/notification-service/notification",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function getApiNotificationServiceNotificationId(
  params: API.getApiNotificationServiceNotificationIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.NotificationDto>(
    `/api/notification-service/notification/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}
