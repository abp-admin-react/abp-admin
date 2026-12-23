import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App, Breadcrumb, ConfigProvider } from 'antd';
import { StrictMode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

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
  NavLink: ({ children }: any) => children,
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
  const icons = [
    'LinkOutlined',
    'QuestionCircleOutlined',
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

vi.mock('../config/defaultSettings', () => ({
  default: { navTheme: 'light' },
}));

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

it('初始化和页面请求都使用 Umi 提供的 App，重复挂载不重放通知', async () => {
  const { innerProvider, rootContainer, request } = await import('./app');
  const handle = request.errorConfig?.errorHandler;
  const serverError = Object.assign(new Error('初始化加载失败'), {
    response: { status: 500 },
  });
  handle?.(serverError, {});
  const { container } = render(
    <StrictMode>
      <ConfigProvider prefixCls="review">
        {rootContainer(<App>{innerProvider(<span>页面内容</span>)}</App>)}
      </ConfigProvider>
    </StrictMode>,
  );
  expect(container.querySelectorAll('.review-app')).toHaveLength(1);
  const first = await screen.findByText('初始化加载失败');
  expect(first.closest('.review-notification-notice')).toBeTruthy();
  expect(screen.getAllByText('初始化加载失败')).toHaveLength(1);
  act(() => {
    handle?.(new Error('请求失败提示'), {});
  });
  const message = await screen.findByText('请求失败提示');
  expect(message.closest('.review-message-notice')).toBeTruthy();
});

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

it('页头保留菜单标题和说明，不重复显示工作标签的父级目录，切页不沿用上一页说明', async () => {
  const { layout } = await import('./app');
  const { breadcrumbRender, breadcrumbProps } = layout({
    initialState: {},
    loading: false,
    error: undefined,
    refresh: async () => {},
    setInitialState: async () => {},
  });
  if (typeof breadcrumbRender !== 'function') throw new Error('没有配置面包屑');
  const { itemRender: _, ...props } = breadcrumbProps ?? {};
  mockHistory.location.pathname = '/administration/features';
  const view = render(
    <Breadcrumb {...props} items={breadcrumbRender([{ title: '平台配额' }])} />,
  );
  expect(screen.getByRole('navigation', { name: '页面标题' })).toBeVisible();
  expect(screen.queryByText('平台管理')).toBeNull();
  expect(screen.getByText('平台配额')).toHaveAttribute('aria-current', 'page');
  expect(screen.queryByText(/文件存储配额/)).toBeNull();
  const featureHelp = screen.getByRole('button', { name: '页面说明' });
  fireEvent.click(featureHelp);
  await waitFor(() =>
    expect(featureHelp).toHaveAccessibleDescription(/文件存储配额/),
  );
  mockHistory.location.pathname = '/administration/audit-logs/';
  view.rerender(<Breadcrumb {...props} items={breadcrumbRender([])} />);
  expect(screen.getByText('接口审计日志')).toBeVisible();
  expect(screen.queryByText(/文件存储配额/)).toBeNull();
  const auditHelp = screen.getByRole('button', { name: '页面说明' });
  fireEvent.click(auditHelp);
  await waitFor(() =>
    expect(auditHelp).toHaveAccessibleDescription(/确认业务是否生效/),
  );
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
    });
    expect(state.grantedPolicies).toEqual({ 'AbpIdentity.Users': true });
    expect(state.settingDrawerOpen).toBe(false);
    expect(state.fetchUserInfo).toBeDefined();
  });

  it('should redirect to login when the session is missing', async () => {
    const { getInitialState } = await import('./app');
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
    });
  });
});
