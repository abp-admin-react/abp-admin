import { request } from '@umijs/max';
import type { AbpValidationError } from '@/requestErrorConfig';
import type { ImpersonationResultDto } from './oidc';
import type { NicknameProperties } from './userNickname';

export type ProfileDto = {
  userName?: string;
  email?: string;
  name?: string;
  surname?: string;
  phoneNumber?: string;
  isExternal?: boolean;
  hasPassword?: boolean;
  concurrencyStamp?: string;
  extraProperties?: NicknameProperties;
};

export async function getMyProfile(signal?: AbortSignal) {
  return request<ProfileDto>('/api/account/my-profile', {
    method: 'GET',
    signal,
  });
}

export async function updateMyProfile(
  data: {
    userName?: string;
    email?: string;
    name?: string;
    surname?: string;
    phoneNumber?: string;
    concurrencyStamp?: string;
    extraProperties?: NicknameProperties;
  },
  onValidationErrors?: (errors: AbpValidationError[]) => boolean,
  signal?: AbortSignal,
) {
  return request<ProfileDto>('/api/account/my-profile', {
    method: 'PUT',
    data,
    onValidationErrors,
    signal,
  });
}

export async function changeMyPassword(
  data: { currentPassword?: string; newPassword: string },
  signal?: AbortSignal,
) {
  return request('/api/account/my-profile/change-password', {
    method: 'POST',
    data,
    signal,
  });
}

export type TwoFactorStatusDto = {
  twoFactorEnabled?: boolean;
  emailConfirmed?: boolean;
  phoneNumberConfirmed?: boolean;
};

export async function getTwoFactorStatus() {
  return request<TwoFactorStatusDto>('/api/app/account-pro/two-factor-status', {
    method: 'GET',
  });
}

export async function setTwoFactorEnabled(enabled: boolean, code?: string) {
  return request('/api/app/account-pro/set-two-factor-enabled', {
    method: 'POST',
    data: { enabled, code },
  });
}

export async function sendTwoFactorCode(data: { provider?: string }) {
  return request('/api/app/account-pro/send-two-factor-code', {
    method: 'POST',
    data,
  });
}

export async function verifyTwoFactorCode(data: {
  code: string;
  provider?: string;
}) {
  return request('/api/app/account-pro/verify-two-factor-code', {
    method: 'POST',
    data,
  });
}

export async function loginWithMagicLink(data: {
  email: string;
  magicLinkToken?: string;
  code?: string;
  tenantName?: string;
}) {
  return request<ImpersonationResultDto>(
    '/api/app/account-pro/login-with-magic-link',
    { method: 'POST', data, skipErrorHandler: true },
  );
}

export async function sendEmailConfirmationCode(email: string) {
  return request('/api/app/account-pro/send-email-confirmation-code', {
    method: 'POST',
    data: { email },
  });
}

export async function confirmEmail(email: string, code: string) {
  return request('/api/app/account-pro/confirm-email', {
    method: 'POST',
    data: { email, code },
  });
}

export async function sendPhoneNumberConfirmationCode(phoneNumber: string) {
  return request('/api/app/account-pro/send-phone-number-confirmation-code', {
    method: 'POST',
    data: { phoneNumber },
  });
}

export async function confirmPhoneNumber(phoneNumber: string, code: string) {
  return request('/api/app/account-pro/confirm-phone-number', {
    method: 'POST',
    data: { phoneNumber, code },
  });
}

export type { ImpersonationResultDto };

export async function impersonateTenant(tenantId: string) {
  return request<ImpersonationResultDto>(
    '/api/app/account-pro/impersonate-tenant',
    { method: 'POST', data: { tenantId } },
  );
}

export async function impersonateUser(userId: string) {
  return request<ImpersonationResultDto>(
    '/api/app/account-pro/impersonate-user',
    { method: 'POST', data: { userId } },
  );
}

export async function backToMyAccount() {
  return request<ImpersonationResultDto>(
    '/api/app/account-pro/back-to-my-account',
    { method: 'POST' },
  );
}
