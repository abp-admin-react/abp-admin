import { request } from "@umijs/max";

export async function postApiAccountRegister(
  body: API.RegisterDto,
  options?: { [key: string]: any }
) {
  return request<API.IdentityUserDto>("/api/account/register", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiAccountResetPassword(
  body: API.ResetPasswordDto,
  options?: { [key: string]: any }
) {
  return request<any>("/api/account/reset-password", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiAccountSendPasswordResetCode(
  body: API.SendPasswordResetCodeDto,
  options?: { [key: string]: any }
) {
  return request<any>("/api/account/send-password-reset-code", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}

export async function postApiAccountVerifyPasswordResetToken(
  body: API.VerifyPasswordResetTokenInput,
  options?: { [key: string]: any }
) {
  return request<boolean>("/api/account/verify-password-reset-token", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}
