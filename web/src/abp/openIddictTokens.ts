import { request } from '@umijs/max';
import { type GridQuery, postGridQuery, withGridScope } from './gridQuery';

export type OpenIddictTokenDto = {
  id: string;
  applicationId?: string | null;
  applicationClientId?: string | null;
  authorizationId?: string | null;
  subject?: string | null;
  userDisplayName?: string | null;
  referenceId?: string | null;
  status?: string | null;
  type?: string | null;
  creationDate?: string | null;
  expirationDate?: string | null;
  redemptionDate?: string | null;
};

export type OpenIddictAuthorizationDto = {
  id: string;
  applicationId?: string | null;
  applicationClientId?: string | null;
  subject?: string | null;
  userDisplayName?: string | null;
  status?: string | null;
  type?: string | null;
  scopes?: string | null;
  creationDate?: string | null;
};

const BASE = '/api/app/open-iddict-token-admin';

export async function revokeOpenIddictToken(id: string) {
  return request(`${BASE}/${id}/revoke-token`, { method: 'POST' });
}

export async function revokeOpenIddictAuthorization(id: string) {
  return request(`${BASE}/${id}/revoke-authorization`, { method: 'POST' });
}

export async function revokeOpenIddictTokensBySubject(subject: string) {
  return request<number>(`${BASE}/revoke-by-subject`, {
    method: 'POST',
    params: { subject },
  });
}

export async function pruneOpenIddictTokens() {
  return request<{ prunedTokens: number; prunedAuthorizations: number }>(
    `${BASE}/prune`,
    { method: 'POST' },
  );
}

type OpenIddictGridScope = {
  applicationId?: string;
  subject?: string;
  status?: string;
  type?: string;
};

export function queryOpenIddictTokens(
  filter: OpenIddictGridScope,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<OpenIddictTokenDto>(
    `${BASE}/query-tokens`,
    withGridScope(input, filter),
    signal,
  );
}

export function queryOpenIddictAuthorizations(
  filter: OpenIddictGridScope,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<OpenIddictAuthorizationDto>(
    `${BASE}/query-authorizations`,
    withGridScope(input, filter),
    signal,
  );
}
