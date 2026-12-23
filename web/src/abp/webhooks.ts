import { request } from '@umijs/max';
import { type GridQuery, postGridQuery, withGridScope } from './gridQuery';

export type WebhookSubscription = {
  id: string;
  webhookUri: string;
  hasSecret: boolean;
  description: string | null;
  isActive: boolean;
  events: string[];
};

export type WebhookSendRecord = {
  id: string;
  subscriptionId: string;
  eventName: string;
  payload: string;
  succeeded: boolean;
  responseStatusCode: number | null;
  responseBody: string | null;
  attemptCount: number;
  lastAttemptTime: string;
};

type SubscriptionInput = {
  webhookUri: string;
  secret?: string;
  description?: string;
  isActive: boolean;
  events: string[];
};

function subscriptionBody(input: SubscriptionInput) {
  return {
    WebhookUri: input.webhookUri,
    Secret: input.secret,
    Description: input.description,
    IsActive: input.isActive,
    Events: input.events,
  };
}

export async function createWebhookSubscription(
  params: SubscriptionInput & { secret: string },
): Promise<WebhookSubscription> {
  return request('/api/app/webhook-subscription', {
    method: 'POST',
    data: subscriptionBody(params),
  });
}

export async function updateWebhookSubscription(
  id: string,
  params: SubscriptionInput,
): Promise<WebhookSubscription> {
  return request(`/api/app/webhook-subscription/${id}`, {
    method: 'PUT',
    data: subscriptionBody(params),
  });
}

export async function deleteWebhookSubscription(id: string): Promise<void> {
  return request(`/api/app/webhook-subscription/${id}`, { method: 'DELETE' });
}

export async function resendWebhookSendRecord(id: string): Promise<void> {
  return request(`/api/app/webhook-send-record/${id}/resend`, {
    method: 'POST',
  });
}

export async function deleteWebhookSendRecord(id: string): Promise<void> {
  return request(`/api/app/webhook-send-record/${id}`, { method: 'DELETE' });
}

export function queryWebhookSubscriptions(
  input: GridQuery,
  signal: AbortSignal,
  subscriptionId?: string,
) {
  return postGridQuery<WebhookSubscription>(
    '/api/app/webhook-subscription/query',
    subscriptionId ? withGridScope(input, { id: subscriptionId }) : input,
    signal,
  );
}

export function queryWebhookSendRecords(
  input: GridQuery,
  signal: AbortSignal,
  subscriptionId?: string,
) {
  return postGridQuery<WebhookSendRecord>(
    '/api/app/webhook-send-record/query',
    subscriptionId ? withGridScope(input, { subscriptionId }) : input,
    signal,
  );
}
