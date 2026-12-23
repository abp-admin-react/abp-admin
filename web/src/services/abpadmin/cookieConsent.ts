import { request } from "@umijs/max";

export async function postApiAppCookieConsentAccept(options?: {
  [key: string]: any;
}) {
  return request<any>("/api/app/cookie-consent/accept", {
    method: "POST",
    ...(options || {}),
  });
}
