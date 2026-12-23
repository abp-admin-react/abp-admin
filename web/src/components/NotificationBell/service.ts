import {
  getApiAppMyNotification,
  getApiAppMyNotificationUnreadCount,
  postApiAppMyNotificationMarkAllAsRead,
} from '@/services/abpadmin/myNotification';

export const myNotificationsQueryKey = ['my-notifications'] as const;

interface MyNotification {
  id: string;
  title?: string | null;
  body?: string | null;
  creationTime: string;
  isRead: boolean;
}

export async function getMyNotifications(params: {
  skipCount?: number;
  maxResultCount?: number;
}) {
  return getApiAppMyNotification({
    SkipCount: params.skipCount ?? 0,
    MaxResultCount: params.maxResultCount ?? 20,
  }) as Promise<{ items?: MyNotification[]; totalCount?: number }>;
}

export async function getMyUnreadCount() {
  return getApiAppMyNotificationUnreadCount() as Promise<{ count?: number }>;
}

export async function markAllMyNotificationsAsRead() {
  return postApiAppMyNotificationMarkAllAsRead();
}
