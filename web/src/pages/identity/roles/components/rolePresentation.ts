export function isBuiltInAdmin(name?: string) {
  return name?.toLowerCase() === 'admin';
}

export function adminRoleLabel(tenantId?: string | null) {
  return tenantId ? '租户管理员' : '平台超级管理员';
}
