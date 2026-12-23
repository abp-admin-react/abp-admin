import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';

const path = '/api/app/notification-management';

export interface NotificationListItem {
  id: string;
  userId: string;
  userName: string | null;
  notificationInfoId: string;
  notificationMethod: string | null;
  success: boolean | null;
  completionTime: string | null;
  failureReason: string | null;
  creationTime: string;
  retryForNotificationId: string | null;
  retryCount: number;
  finalSuccess: boolean | null;
}

interface NotificationAttempt {
  id: string;
  success: boolean | null;
  completionTime: string | null;
  failureReason: string | null;
  creationTime: string;
}

export interface NotificationDetail extends NotificationListItem {
  notificationInfoProperties: Record<string, unknown> | null;
  attempts: NotificationAttempt[];
}

export interface NotificationBroadcast {
  id: string;
  targetType: string | null;
  targetId: string | null;
  notificationMethods: string | null;
  title: string | null;
  body: string | null;
  totalCount: number;
  sentCount: number;
  failedCount: number;
  state: string | null;
  creationTime: string;
  completionTime: string | null;
}

export type NotificationSession = {
  expectedUserId: string;
  expectedTenantId: string | null;
};

export interface BroadcastInput {
  targetType: string;
  targetId?: string;
  notificationMethods: string[];
  title: string;
  body: string;
  smsText?: string;
  smsProperties?: Record<string, unknown>;
}

export async function getNotificationDetail(id: string) {
  return request<NotificationDetail>(`${path}/${id}`);
}

export async function retryNotification(
  id: string,
  session: NotificationSession,
) {
  return request<void>(`${path}/${id}/retry`, {
    method: 'POST',
    ...session,
    showRequestError: true,
  });
}

export function previewAudience(
  data: {
    targetType: string;
    targetId?: string | null;
    userIds?: string[] | null;
  },
  session: NotificationSession,
  signal: AbortSignal,
) {
  return request<{
    tenantId: string | null;
    tenantName: string | null;
    count: number;
  }>(`${path}/preview-audience`, {
    method: 'POST',
    data,
    ...session,
    showRequestError: true,
    signal,
  });
}

export async function broadcastNotification(
  data: BroadcastInput,
  session: NotificationSession,
) {
  return request<string>(`${path}/broadcast`, {
    method: 'POST',
    data,
    ...session,
    showRequestError: true,
  });
}

export async function sendNotificationToUsers(
  data: {
    userIds: string[];
    notificationMethods: string[];
    title: string;
    body: string;
    smsText?: string;
    smsProperties?: Record<string, unknown>;
    tenantId?: string;
  },
  session: NotificationSession,
) {
  return request<void>(`${path}/send-to-users`, {
    method: 'POST',
    data,
    ...session,
    showRequestError: true,
  });
}

export async function getBroadcast(id: string, session: NotificationSession) {
  return request<NotificationBroadcast>(`${path}/${id}/broadcast`, {
    ...session,
  });
}

export function queryNotifications(
  includeRetries: boolean,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<NotificationListItem>(
    `/api/app/notification-management/query?includeRetries=${includeRetries}`,
    input,
    signal,
  );
}
