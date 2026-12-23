import { request } from "@umijs/max";

export async function deleteApiAppGdprRequestCurrentUserAccount(
  body: API.DeleteAccountInput,
  options?: { [key: string]: any }
) {
  return request<any>("/api/app/gdpr-request/current-user-account", {
    method: "DELETE",
    headers: {
      "Content-Type": "application/json",
    },
    data: body,
    ...(options || {}),
  });
}
