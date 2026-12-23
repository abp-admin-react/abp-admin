const STORAGE_PREFIX = 'abpadmin:';

export const STORAGE_KEYS = {
  tenant: `${STORAGE_PREFIX}tenant`,
  idleLastActivity: `${STORAGE_PREFIX}idle-last-activity`,
  financeUseMock: `${STORAGE_PREFIX}finance.useMock`,
  financeShellAccess: `${STORAGE_PREFIX}finance.shellAccess`,
  oidcPrefix: `${STORAGE_PREFIX}oidc.`,
} as const;
