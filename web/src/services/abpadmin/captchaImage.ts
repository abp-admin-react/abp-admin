import { request } from "@umijs/max";

export async function getApiAppCaptchaImage(options?: { [key: string]: any }) {
  return request<API.CaptchaImageDto>("/api/app/captcha-image", {
    method: "GET",
    ...(options || {}),
  });
}
