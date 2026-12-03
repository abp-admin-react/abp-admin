import { beforeEach, describe, expect, it, vi } from 'vitest';

// Mock all heavy dependencies before importing app
const mockReplace = vi.fn();
const mockHistory = {
  location: {
    pathname: '/administration',
    search: '',
    hash: '',
  },
  replace: mockReplace,
};

const mockGetUser = vi.fn();
const mockGetApplicationConfiguration = vi.fn();
const mockGetCurrentAccountStatus = vi.fn();
const mockSyncTenantFromSubdomain = vi.fn();

vi.mock('@umijs/max', () => ({
  history: mockHistory,
  Link: ({ children }: any) => children,
}));

vi.mock('@/abp/oidc', () => ({
  getUserManager: () => ({
    getUser: mockGetUser,
  }),
}));

vi.mock('@/abp/config', () => ({
  getApplicationConfiguration: mockGetApplicationConfiguration,
}));

vi.mock('@/abp/identity', () => ({
  getCurrentAccountStatus: mockGetCurrentAccountStatus,
}));

vi.mock('@/abp/subdomain', () => ({
  syncTenantFromSubdomain: mockSyncTenantFromSubdomain,
}));

vi.mock('@/components', () => ({
  AvatarDropdown: () => null,
  CookieConsent: () => null,
  ErrorBoundary: ({ children }: any) => children,
  ImpersonationBanner: () => null,
  LangDropdown: () => null,
  OfflineBanner: () => null,
  VersionDropdown: () => null,
}));

vi.mock('@ant-design/pro-components', () => ({
  SettingDrawer: () => null,
}));

vi.mock('@ant-design/icons', () => {
  // app.tsx（LinkOutlined）与动态菜单图标映射 src/abp/menuIcons.ts 都从这里取名
  const icons = [
    'LinkOutlined',
    'SmileOutlined',
    'AppstoreOutlined',
    'ClusterOutlined',
    'TeamOutlined',
    'SafetyOutlined',
    'ControlOutlined',
    'GlobalOutlined',
    'HistoryOutlined',
    'FileTextOutlined',
    'FileSearchOutlined',
    'FolderOutlined',
    'PayCircleOutlined',
    'AlipayCircleOutlined',
    'WechatOutlined',
    'CreditCardOutlined',
    'SettingOutlined',
    'DesktopOutlined',
    'ThunderboltOutlined',
    'ClockCircleOutlined',
    'BellOutlined',
    'TableOutlined',
    'FolderOpenOutlined',
    'DatabaseOutlined',
    'UserOutlined',
    'MenuOutlined',
    // 菜单重排新增（menuIcons.ts 注册表扩充，测试 mock 同步名单）
    'DashboardOutlined',
    'ShoppingCartOutlined',
    'WalletOutlined',
    'MoneyCollectOutlined',
    'SendOutlined',
    'AuditOutlined',
    'SearchOutlined',
    'MonitorOutlined',
    'CloudOutlined',
    'ExperimentOutlined',
    'CalculatorOutlined',
    'FundOutlined',
    'BankOutlined',
    'ProfileOutlined',
    'CalendarOutlined',
    'SwapOutlined',
    'HddOutlined',
  ];
  return Object.fromEntries(icons.map((name) => [name, () => null]));
});

vi.mock('./requestErrorConfig', () => ({
  errorConfig: {},
  // app.tsx 的 NotificationInstanceBridge 会调用；mock 必须提供，否则首个渲染用例即挂
  setNotificationInstance: vi.fn(),
}));

vi.mock('../config/defaultSettings', () => ({
  default: { navTheme: 'light' },
}));

/** 让 OIDC 会话与 ABP 应用配置都表现为“已登录的管理员” */
function mockAuthenticatedUser() {
  mockGetUser.mockResolvedValue({ expired: false });
  mockGetApplicationConfiguration.mockResolvedValue({
    currentUser: {
      isAuthenticated: true,
      id: '1',
      userName: 'tester',
      name: 'Test User',
      email: 'test@example.com',
      roles: ['admin'],
    },
    auth: { grantedPolicies: { 'AbpIdentity.Users': true } },
    currentTenant: { isAvailable: false },
    setting: { values: {} },
  });
}

it('refreshes the runtime menu request key after role permissions change', async () => {
  const { layout } = await import('./app');
  const state = {
    currentUser: { userid: '1' },
    currentTenant: { id: 'tenant-1' },
  };
  const model = {
    initialState: state,
    loading: false,
    error: undefined,
    refresh: async () => {},
    setInitialState: async () => {},
  };

  expect(layout(model).menu?.params).toMatchObject({
    user: '1',
    tenant: 'tenant-1',
    rolePermissionRevision: 0,
  });
  expect(
    layout({ ...model, initialState: { ...state, rolePermissionRevision: 1 } })
      .menu?.params,
  ).toMatchObject({ user: '1', tenant: 'tenant-1', rolePermissionRevision: 1 });
});

describe('app getInitialState', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockHistory.location = {
      pathname: '/administration',
      search: '',
      hash: '',
    };
    mockSyncTenantFromSubdomain.mockResolvedValue({ mode: 'host' });
    mockGetCurrentAccountStatus.mockResolvedValue({
      shouldChangePassword: false,
    });
  });

  it('should fetch currentUser when not on login page', async () => {
    const { getInitialState } = await import('./app');
    mockAuthenticatedUser();

    const state = await getInitialState();

    expect(mockGetApplicationConfiguration).toHaveBeenCalledTimes(1);
    expect(mockGetCurrentAccountStatus).toHaveBeenCalledTimes(1);
    expect(state.currentUser).toEqual({
      name: 'Test User',
      userid: '1',
      email: 'test@example.com',
      userName: 'tester',
      roles: ['admin'],
      access: 'admin',
    });
    expect(state.grantedPolicies).toEqual({ 'AbpIdentity.Users': true });
    expect(state.settingDrawerOpen).toBe(false);
    expect(state.fetchUserInfo).toBeDefined();
  });

  it('should redirect to login when the session is missing', async () => {
    const { getInitialState } = await import('./app');
    // 无有效 OIDC 会话 → fetchUserInfo 返回 undefined
    mockGetUser.mockResolvedValue(null);

    const state = await getInitialState();

    expect(mockReplace).toHaveBeenCalledWith('/user/login');
    expect(state.currentUser).toBeUndefined();
  });

  it('在首屏与会话刷新中使用昵称展示，并保留原登录标识', async () => {
    const { getInitialState } = await import('./app');
    mockAuthenticatedUser();
    mockGetCurrentAccountStatus.mockResolvedValue({
      shouldChangePassword: false,
      nickname: '同名用户',
    });
    const state = await getInitialState();
    expect(state.currentUser).toMatchObject({
      name: '同名用户',
      userName: 'tester',
    });
    expect(await state.fetchUserInfo?.()).toMatchObject({
      name: '同名用户',
      userName: 'tester',
    });
  });

  it('should require a manual retry when the management API rejects a locally valid session', async () => {
    const { getInitialState } = await import('./app');
    mockGetUser.mockResolvedValue({
      expired: false,
      access_token: 'valid-local-token',
    });
    mockGetApplicationConfiguration.mockRejectedValue(
      new Error('Management API unavailable'),
    );

    const state = await getInitialState();

    expect(mockReplace).toHaveBeenCalledExactlyOnceWith('/user/login?retry=1');
    expect(state.currentUser).toBeUndefined();
  });

  it.each(['/user/login', '/user/callback', '/tenant-not-found', '/Error'])(
    'keeps %s public without starting an authenticated session',
    async (pathname) => {
      const { getInitialState } = await import('./app');
      mockHistory.location = {
        pathname,
        search: '',
        hash: '',
      };

      const state = await getInitialState();

      expect(mockGetUser).not.toHaveBeenCalled();
      expect(mockGetApplicationConfiguration).not.toHaveBeenCalled();
      expect(mockGetCurrentAccountStatus).not.toHaveBeenCalled();
      expect(state.currentUser).toBeUndefined();
      expect(state.sessionGeneration).toBeUndefined();
      expect(state.fetchUserInfo).toBeDefined();
    },
  );

  it('gives each authenticated bootstrap its own generation for the same user and tenant', async () => {
    const { getInitialState } = await import('./app');
    mockAuthenticatedUser();
    const first = await getInitialState();
    const second = await getInitialState();
    expect(first.sessionGeneration).toEqual(expect.any(Number));
    expect(second.sessionGeneration).not.toBe(first.sessionGeneration);
    expect(mockGetApplicationConfiguration).toHaveBeenCalledTimes(2);
  });

  it('reads the account once and lets the password page check expiry on arrival', async () => {
    const { getInitialState } = await import('./app');
    mockAuthenticatedUser();
    mockGetCurrentAccountStatus.mockResolvedValue({
      shouldChangePassword: true,
    });
    await getInitialState();
    expect(mockReplace).toHaveBeenCalledExactlyOnceWith(
      '/account/force-change-password',
    );
    mockHistory.location.pathname = '/account/force-change-password';
    const state = await getInitialState();
    expect(state.currentUser?.userid).toBe('1');
    expect(mockGetCurrentAccountStatus).toHaveBeenCalledTimes(1);
    expect(mockGetApplicationConfiguration).toHaveBeenCalledTimes(2);
  });

  it('redirects an unknown tenant before requesting the account or application configuration', async () => {
    const { getInitialState } = await import('./app');
    mockSyncTenantFromSubdomain.mockResolvedValue({ mode: 'missing' });
    const state = await getInitialState();
    expect(state.tenantMissing).toBe(true);
    expect(state.sessionGeneration).toBeUndefined();
    expect(mockReplace).toHaveBeenCalledExactlyOnceWith('/tenant-not-found');
    expect(mockGetUser).not.toHaveBeenCalled();
    expect(mockGetApplicationConfiguration).not.toHaveBeenCalled();
  });

  it('should not carry a protected page into login as a return destination', async () => {
    const { getInitialState } = await import('./app');
    mockHistory.location = {
      pathname: '/system/server-monitor',
      search: '?refresh=1',
      hash: '#status',
    };
    mockGetUser.mockResolvedValue(null);

    await getInitialState();

    expect(mockReplace).toHaveBeenCalledExactlyOnceWith('/user/login');
  });

  it('should include default settings in initial state', async () => {
    const { getInitialState } = await import('./app');
    mockAuthenticatedUser();

    const state = await getInitialState();

    expect(state.settings).toEqual({ navTheme: 'light' });
  });

  it('fetchUserInfo should return user data on success', async () => {
    const { getInitialState } = await import('./app');
    mockAuthenticatedUser();

    const state = await getInitialState();

    const user = await state.fetchUserInfo?.();
    expect(user).toEqual({
      name: 'Test User',
      userid: '1',
      email: 'test@example.com',
      userName: 'tester',
      roles: ['admin'],
      access: 'admin',
    });
  });
});
