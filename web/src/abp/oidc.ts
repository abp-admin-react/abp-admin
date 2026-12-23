import { User, UserManager, WebStorageStateStore } from 'oidc-client-ts';
import { abpEnv } from './env';
import { STORAGE_KEYS } from './storageKeys';
import { getTenantId, type StoredTenant, setStoredTenant } from './tenant';

let manager: UserManager | undefined;
const sessionReplaced = new EventTarget();

export function onSessionChanged(listener: () => void) {
  const events = getUserManager().events;
  const offLoad = events.addUserLoaded(listener);
  const offUnload = events.addUserUnloaded(listener);
  const onStorage = (event: StorageEvent) => {
    if (
      event.key === null ||
      event.key.startsWith(STORAGE_KEYS.oidcPrefix) ||
      event.key === STORAGE_KEYS.tenant
    ) {
      listener();
    }
  };
  window.addEventListener('storage', onStorage);
  sessionReplaced.addEventListener('change', listener);
  return () => {
    offLoad();
    offUnload();
    window.removeEventListener('storage', onStorage);
    sessionReplaced.removeEventListener('change', listener);
  };
}

export function getUserManager(): UserManager {
  if (!manager) {
    const origin = window.location.origin;
    manager = new UserManager({
      authority: abpEnv.authority,
      metadataUrl: `${abpEnv.authority}/.well-known/openid-configuration`,
      metadataSeed: {
        authorization_endpoint: `${abpEnv.authority}/connect/authorize`,
        token_endpoint: `${abpEnv.authority}/connect/token`,
        // 外部约束：ABP 注册的吊销端点是 /connect/revocat。修改风险：改用 /connect/revocation 会使发现文档不可用时无法吊销令牌。
        revocation_endpoint: `${abpEnv.authority}/connect/revocat`,
        end_session_endpoint: `${abpEnv.authority}/connect/endsession`,
        userinfo_endpoint: `${abpEnv.authority}/connect/userinfo`,
        jwks_uri: `${abpEnv.authority}/.well-known/jwks`,
      },
      client_id: abpEnv.clientId,
      redirect_uri: `${origin}/user/callback`,
      post_logout_redirect_uri: `${origin}/user/login`,
      response_type: 'code',
      scope: abpEnv.scope,
      automaticSilentRenew: false,
      loadUserInfo: false,
      userStore: new WebStorageStateStore({
        store: window.localStorage,
        prefix: STORAGE_KEYS.oidcPrefix,
      }),
      stateStore: new WebStorageStateStore({
        store: window.sessionStorage,
        prefix: STORAGE_KEYS.oidcPrefix,
      }),
    });
  }
  return manager;
}

export async function getAccessToken(): Promise<string | undefined> {
  return (await getAccessTokenSnapshot())?.token;
}

export async function getAccessTokenSnapshot(): Promise<
  { token: string; userId?: string } | undefined
> {
  const user = await getUserManager().getUser();
  if (!user || user.expired) {
    return undefined;
  }
  return { token: user.access_token, userId: user.profile?.sub };
}

type StartLoginOptions = {
  tenant?: StoredTenant;
  replace?: boolean;
};

type LoginTenantState = { loginTenant: StoredTenant };

export async function startLogin({
  tenant,
  replace = false,
}: StartLoginOptions = {}) {
  const tenantId = tenant === undefined ? getTenantId() : tenant?.id;
  const extraQueryParams: Record<string, string> = {};
  if (tenant === null) {
    extraQueryParams.hostLogin = '1';
  } else if (tenantId) {
    extraQueryParams.__tenant = tenantId;
    extraQueryParams.prompt = 'login';
  }
  await getUserManager().signinRedirect({
    extraQueryParams,
    ...(tenant !== undefined && {
      state: { loginTenant: tenant } satisfies LoginTenantState,
    }),
    ...(replace && { redirectMethod: 'replace' }),
  });
}

export async function switchAccount() {
  const tenantId = getTenantId();
  await getUserManager().signinRedirect({
    extraQueryParams: tenantId
      ? { __tenant: tenantId, prompt: 'select_account' }
      : { prompt: 'select_account', hostLogin: '1' },
  });
}

export async function completeLogin() {
  const user = await getUserManager().signinRedirectCallback();
  const state = user.state as LoginTenantState | undefined;
  if (state?.loginTenant !== undefined) {
    setStoredTenant(state.loginTenant);
  }
  return user;
}

export async function logout() {
  const tenantId = getTenantId();
  await getUserManager().signoutRedirect({
    extraQueryParams: tenantId ? { __tenant: tenantId } : {},
  });
}

export type ImpersonationResultDto = {
  accessToken: string;
  tokenType?: string;
  expiresIn?: number;
  refreshToken?: string;
};

function decodeJwtPayload(token: string): Record<string, unknown> {
  const payload = token.split('.')[1] || '';
  const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
  const json = decodeURIComponent(
    atob(base64)
      .split('')
      .map((c) => `%${`00${c.charCodeAt(0).toString(16)}`.slice(-2)}`)
      .join(''),
  );
  return JSON.parse(json) as Record<string, unknown>;
}

export async function getImpersonatorUserId(): Promise<string | undefined> {
  const token = await getAccessToken();
  if (!token) {
    return undefined;
  }
  try {
    const payload = decodeJwtPayload(token);
    return (payload.impersonator_userid as string) || undefined;
  } catch {
    return undefined;
  }
}

export async function applyImpersonatedTokens(
  result: ImpersonationResultDto,
): Promise<void> {
  const manager = getUserManager();
  const existing = await manager.getUser();
  if (!existing) {
    throw new Error('当前没有有效会话，无法切换身份');
  }

  const payload = decodeJwtPayload(result.accessToken);
  const profile = {
    ...existing.profile,
    ...payload,
  } as typeof existing.profile;

  const user = new User({
    access_token: result.accessToken,
    refresh_token: result.refreshToken ?? existing.refresh_token,
    token_type: result.tokenType || 'Bearer',
    scope: existing.scope,
    profile,
    session_state: existing.session_state,
    expires_at: result.expiresIn
      ? Math.floor(Date.now() / 1000) + result.expiresIn
      : existing.expires_at,
  });
  await manager.storeUser(user);
  sessionReplaced.dispatchEvent(new Event('change'));
}

export async function applyTokensForNewSession(
  result: ImpersonationResultDto,
): Promise<void> {
  const payload = decodeJwtPayload(result.accessToken);

  const user = new User({
    access_token: result.accessToken,
    refresh_token: result.refreshToken,
    token_type: result.tokenType || 'Bearer',
    scope: abpEnv.scope,
    profile: payload as unknown as User['profile'],
    expires_at: result.expiresIn
      ? Math.floor(Date.now() / 1000) + result.expiresIn
      : undefined,
  });
  await getUserManager().storeUser(user);
  sessionReplaced.dispatchEvent(new Event('change'));
}
