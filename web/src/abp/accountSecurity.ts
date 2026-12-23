import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';
import type { ImpersonationResultDto } from './oidc';

export type LoginMethodsDto = {
  hasPassword: boolean;
  twoFactorEnabled: boolean;
  authenticatorEnabled: boolean;
  hasConfirmedContact: boolean;
  passkeyCount: number;
  externalLoginCount: number;
};

export function getLoginMethods() {
  return request<LoginMethodsDto>('/api/app/account-security/login-methods');
}

export type UserLoginDto = {
  loginProvider: string;
  providerKey: string;
  providerDisplayName?: string;
};

export async function removeExternalLogin(data: {
  loginProvider: string;
  providerKey: string;
}) {
  return request('/api/app/account-security/remove-login', {
    method: 'POST',
    data,
  });
}

export type AuthenticatorStatusDto = {
  enabled: boolean;
  hasAuthenticatorKey: boolean;
};

export async function getAuthenticatorStatus() {
  return request<AuthenticatorStatusDto>(
    '/api/app/account-security/authenticator-status',
    { method: 'GET' },
  );
}

export async function resetAuthenticatorKey() {
  return request<{ sharedKey: string; authenticatorUri: string }>(
    '/api/app/account-security/reset-authenticator-key',
    { method: 'POST' },
  );
}

export async function enableAuthenticator(code: string) {
  return request<{ recoveryCodes: string[] }>(
    '/api/app/account-security/enable-authenticator',
    { method: 'POST', data: { code } },
  );
}

export async function disableAuthenticator(code: string) {
  return request('/api/app/account-security/disable-authenticator', {
    method: 'POST',
    data: { code },
  });
}

export type IdentityUserDelegationDto = {
  id: string;
  sourceUserId: string | null;
  targetUserId: string | null;
  sourceUserName: string | null;
  targetUserName: string | null;
  startTime: string;
  endTime: string;
  isActive: boolean;
};

export async function createDelegation(data: {
  targetUserId: string;
  startTime: string;
  endTime: string;
}) {
  return request<IdentityUserDelegationDto>(
    '/api/app/identity-user-delegation/delegate',
    { method: 'POST', data },
  );
}

export async function deleteDelegation(id: string) {
  return request(`/api/app/identity-user-delegation/${id}`, {
    method: 'DELETE',
  });
}

export async function startDelegation(id: string) {
  return request<ImpersonationResultDto>(
    `/api/app/identity-user-delegation/${id}/start`,
    { method: 'POST' },
  );
}

export type UserPasskeyDto = {
  credentialId: string;
  name?: string;
  createdAt?: string;
};

export async function getPasskeyCreationOptions() {
  return request<{ json: string }>(
    '/api/app/account-passkey/creation-options',
    { method: 'GET' },
  );
}

export async function registerPasskey(data: {
  credentialJson: string;
  name?: string;
}) {
  return request('/api/app/account-passkey/register', {
    method: 'POST',
    data,
  });
}

export async function deletePasskey(credentialId: string) {
  return request(
    `/api/app/account-passkey/${encodeURIComponent(credentialId)}`,
    { method: 'DELETE' },
  );
}

export function linkExternalLogin(provider: string) {
  const form = document.createElement('form');
  form.method = 'POST';
  form.action = '/Account/LinkLogin';
  form.style.display = 'none';

  const providerInput = document.createElement('input');
  providerInput.name = 'Provider';
  providerInput.value = provider;
  form.appendChild(providerInput);

  const returnInput = document.createElement('input');
  returnInput.name = 'ReturnUrl';
  returnInput.value = window.location.href;
  form.appendChild(returnInput);

  document.body.appendChild(form);
  form.submit();
}

export function queryPasskeys(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<UserPasskeyDto>(
    '/api/app/account-passkey/query',
    input,
    signal,
  );
}

export function queryExternalLogins(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<UserLoginDto>(
    '/api/app/account-security/query-logins',
    input,
    signal,
  );
}

export function queryReceivedDelegations(
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<IdentityUserDelegationDto>(
    '/api/app/identity-user-delegation/query-received',
    input,
    signal,
  );
}

export function querySentDelegations(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<IdentityUserDelegationDto>(
    '/api/app/identity-user-delegation/query-sent',
    input,
    signal,
  );
}
