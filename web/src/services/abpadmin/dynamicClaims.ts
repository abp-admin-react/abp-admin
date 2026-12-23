import { request } from "@umijs/max";

export async function postApiAccountDynamicClaimsRefresh(options?: {
  [key: string]: any;
}) {
  return request<any>("/api/account/dynamic-claims/refresh", {
    method: "POST",
    ...(options || {}),
  });
}
