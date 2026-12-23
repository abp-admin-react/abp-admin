import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';

type OpenIddictApplicationGrants = {
  allowAuthorizationCodeFlow?: boolean;
  allowImplicitFlow?: boolean;
  allowHybridFlow?: boolean;
  allowPasswordFlow?: boolean;
  allowClientCredentialsFlow?: boolean;
  allowRefreshTokenFlow?: boolean;
  allowTokenExchangeFlow?: boolean;
  allowDeviceAuthorizationFlow?: boolean;
  enableEndSessionEndpoint?: boolean;
  enablePushedAuthorizationEndpoint?: boolean;
  requirePkce?: boolean;
  requirePushedAuthorization?: boolean;
  scopes?: string[];
  extensionGrantTypes?: string[];
};

export type OpenIddictApplicationDto = OpenIddictApplicationGrants & {
  id: string;
  clientId?: string | null;
  displayName?: string | null;
  clientType?: string | null;
  applicationType?: string | null;
  consentType?: string | null;
  clientUri?: string | null;
  logoUri?: string | null;
  redirectUris?: string | null;
  postLogoutRedirectUris?: string | null;
  frontChannelLogoutUri?: string | null;
};

export type CreateOpenIddictApplicationInput = OpenIddictApplicationGrants & {
  clientId: string;
  displayName: string;
  clientType: string;
  applicationType: string;
  consentType: string;
  clientSecret?: string;
  jsonWebKeySet?: string;
  clientUri?: string;
  logoUri?: string;
  redirectUris?: string;
  postLogoutRedirectUris?: string;
  frontChannelLogoutUri?: string;
};

export type OpenIddictScopeDto = {
  id: string;
  name?: string | null;
  displayName?: string | null;
  description?: string | null;
  resources?: string | null;
};

export type OpenIddictScopeLookupDto = {
  name: string;
  displayName?: string | null;
  isBuiltIn: boolean;
};

export async function createOpenIddictApplication(
  data: CreateOpenIddictApplicationInput,
) {
  return request<OpenIddictApplicationDto>('/api/app/open-iddict-application', {
    method: 'POST',
    data,
  });
}

export async function updateOpenIddictApplication(
  id: string,
  data: CreateOpenIddictApplicationInput,
) {
  return request<OpenIddictApplicationDto>(
    `/api/app/open-iddict-application/${id}`,
    {
      method: 'PUT',
      data,
    },
  );
}

export async function deleteOpenIddictApplication(id: string) {
  return request(`/api/app/open-iddict-application/${id}`, {
    method: 'DELETE',
  });
}

export async function createOpenIddictScope(
  data: Pick<
    OpenIddictScopeDto,
    'name' | 'displayName' | 'description' | 'resources'
  >,
) {
  return request<OpenIddictScopeDto>('/api/app/open-iddict-scope', {
    method: 'POST',
    data,
  });
}

export async function updateOpenIddictScope(
  id: string,
  data: Pick<
    OpenIddictScopeDto,
    'name' | 'displayName' | 'description' | 'resources'
  >,
) {
  return request<OpenIddictScopeDto>(`/api/app/open-iddict-scope/${id}`, {
    method: 'PUT',
    data,
  });
}

export async function deleteOpenIddictScope(id: string) {
  return request(`/api/app/open-iddict-scope/${id}`, { method: 'DELETE' });
}

export async function getOpenIddictScopeAll() {
  return request<{ items: OpenIddictScopeLookupDto[] }>(
    '/api/app/open-iddict-scope/all',
    { method: 'GET' },
  );
}

export async function getOpenIddictApplicationTokenLifetime(id: string) {
  return request<Record<string, number | null>>(
    `/api/app/open-iddict-application/${id}/token-lifetime`,
    { method: 'GET' },
  );
}

export async function updateOpenIddictApplicationTokenLifetime(
  id: string,
  data: Record<string, number | null>,
) {
  return request<Record<string, number | null>>(
    `/api/app/open-iddict-application/${id}/token-lifetime`,
    { method: 'PUT', data },
  );
}

export async function generateOpenIddictAccessToken(
  id: string,
  data: { clientSecret: string; scopes?: string[] },
) {
  return request<{
    accessToken: string;
    tokenType: string;
    expiresInSeconds: number;
    grantedScopes: string[];
  }>(`/api/app/open-iddict-application/${id}/generate-access-token`, {
    method: 'POST',
    data,
  });
}

export function queryOpenIddictApplications(
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<OpenIddictApplicationDto>(
    '/api/app/open-iddict-application/query',
    input,
    signal,
  );
}

export function queryOpenIddictScopes(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<OpenIddictScopeDto>(
    '/api/app/open-iddict-scope/query',
    input,
    signal,
  );
}
