import { type GridQuery, postGridQuery } from './gridQuery';
import { request } from '@umijs/max';

export interface GdprRequestDto {
  id: string;
  creationTime: string;
  readyTime: string;
}

export async function createGdprRequest() {
  return request<string>('/api/app/gdpr-request', { method: 'POST' });
}

export async function isNewGdprRequestAllowed() {
  return request<boolean>('/api/app/gdpr-request/is-new-request-allowed', {
    method: 'POST',
  });
}

export async function getGdprDownloadToken(requestId: string) {
  return request<string>(
    `/api/app/gdpr-request/download-token/${encodeURIComponent(requestId)}`,
    { method: 'GET' },
  );
}

export function getGdprDownloadUrl(requestId: string, token: string) {
  return `/api/app/gdpr-request/download?requestId=${encodeURIComponent(
    requestId,
  )}&token=${encodeURIComponent(token)}`;
}

export async function deleteCurrentUserAccount(password: string) {
  return request('/api/app/gdpr-request/current-user-account', {
    method: 'DELETE',
    data: { password },
  });
}

export function queryGdprRequests(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<GdprRequestDto>(
    '/api/app/gdpr-request/query',
    input,
    signal,
  );
}
