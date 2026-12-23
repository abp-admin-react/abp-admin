import { STORAGE_KEYS } from './storageKeys';

const KEY = STORAGE_KEYS.tenant;

export type StoredTenant = {
  id: string;
  name: string;
} | null;

export function getTenantNameFromHost(): string | undefined {
  if (typeof window === 'undefined') {
    return undefined;
  }
  const host = window.location.hostname.toLowerCase();
  const suffix = '.localhost';
  if (!host.endsWith(suffix)) return undefined;
  const name = host.slice(0, -suffix.length);
  return name && name !== 'www' ? name : undefined;
}

export function isSubdomainTenantMode() {
  return !!getTenantNameFromHost();
}

export function getStoredTenant(): StoredTenant {
  try {
    const raw = localStorage.getItem(KEY);
    return raw ? (JSON.parse(raw) as StoredTenant) : null;
  } catch {
    return null;
  }
}

export function setStoredTenant(tenant: StoredTenant) {
  if (!tenant) {
    localStorage.removeItem(KEY);
    return;
  }
  localStorage.setItem(KEY, JSON.stringify(tenant));
}

export function getTenantId(): string | undefined {
  return getStoredTenant()?.id;
}

export function getAbpHeaders(): Record<string, string> {
  const tenantId = getTenantId();
  return tenantId ? { __tenant: tenantId } : {};
}
