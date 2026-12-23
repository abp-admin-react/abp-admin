import { request } from "@umijs/max";

export async function getApiAppMyNotification(
  params: API.getApiAppMyNotificationParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1MyNotificationDto>(
    "/api/app/my-notification",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function postApiAppMyNotificationMarkAllAsRead(options?: {
  [key: string]: any;
}) {
  return request<any>("/api/app/my-notification/mark-all-as-read", {
    method: "POST",
    ...(options || {}),
  });
}

export async function getApiAppMyNotificationUnreadCount(options?: {
  [key: string]: any;
}) {
  return request<API.UnreadCountDto>("/api/app/my-notification/unread-count", {
    method: "GET",
    ...(options || {}),
  });
}
