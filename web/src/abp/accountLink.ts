import { type GridQuery, postGridQuery } from './gridQuery';
import { request } from '@umijs/max';
import type { ImpersonationResultDto } from './oidc';

export type LinkedAccountDto = {
  linkId: string;
  userId: string;
  userName: string;
  emailAddress: string;
  tenantId?: string;
};

export async function linkAccount(data: {
  userNameOrEmail: string;
  password: string;
}) {
  return request<LinkedAccountDto>('/api/app/account-link/link', {
    method: 'POST',
    data,
    skipErrorHandler: true,
  });
}

export async function unlinkAccount(id: string) {
  return request(`/api/app/account-link/${id}`, { method: 'DELETE' });
}

export async function switchToLinkedAccount(id: string) {
  return request<ImpersonationResultDto>(`/api/app/account-link/${id}/switch`, {
    method: 'POST',
  });
}

export function queryLinkedAccounts(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<LinkedAccountDto>(
    '/api/app/account-link/query',
    input,
    signal,
  );
}
