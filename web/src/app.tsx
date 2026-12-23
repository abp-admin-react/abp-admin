import {
  type Settings as LayoutSettings,
  type MenuDataItem,
  SettingDrawer,
} from '@ant-design/pro-components';
import { QueryClientProvider } from '@tanstack/react-query';
import {
  type RequestConfig,
  type RunTimeLayoutConfig,
  history,
  NavLink,
} from '@umijs/max';
import { App as AntdApp, Tag } from 'antd';
import { type ReactNode, useLayoutEffect } from 'react';
import { getApplicationConfiguration } from '@/abp/config';
import { getCurrentAccountStatus } from '@/abp/identity';
import { getMyAvatarInfo } from '@/abp/imaging';
import { toMenuIcon } from '@/abp/menuIcons';
import { describeMenuItem } from '@/abp/menuPresentation';
import { getMyMenu, type MyMenuItemDto } from '@/abp/menus';
import type { ModuleAvailability } from '@/abp/moduleManagement';
import { getUserManager } from '@/abp/oidc';
import { syncTenantFromSubdomain } from '@/abp/subdomain';
import type {
  AbpApplicationConfiguration,
  AbpCurrentTenant,
} from '@/abp/types';
import {
  AvatarDropdown,
  CookieConsent,
  ErrorBoundary,
  LangDropdown,
  NotificationBell,
  OfflineBanner,
  RuntimeStatus,
  VersionDropdown,
} from '@/components';
import CurrentPageAccess from '@/components/CurrentPageAccess';
import { pageBreadcrumb } from '@/components/PageHelp';
import renderSidebarMenu from '@/components/SidebarMenu';
import { routeRegistry } from '@/pages/menus/routeRegistry';
import { queryClient } from '@/queryClient';
import { bindRequestFeedback, errorConfig } from '@/requestErrorConfig';
import { isSafeMenuPath, LOGIN_RETRY_PATH } from '@/utils/redirect';
import defaultSettings from '../config/defaultSettings';

const loginPath = '/user/login';
const forceChangePasswordPath = '/account/force-change-password';
const publicPaths = [
  loginPath,
  '/user/callback',
  '/tenant-not-found',
  '/Error',
];
const skipPasswordCheckPaths = [forceChangePasswordPath];

function toMenuData(
  items: MyMenuItemDto[],
  moduleAvailability?: ModuleAvailability,
  parentLocaleKey = 'menu',
  parentPosition = '',
): MenuDataItem[] {
  return items
    .filter(
      (item) =>
        item.path === null ||
        item.path === undefined ||
        isSafeMenuPath(item.path),
    )
    .map((item, index) => {
      const position = `${parentPosition}.${index}`;
      const { legacyLocaleKey, title, locale } = describeMenuItem(
        item,
        parentLocaleKey,
        index,
        moduleAvailability?.states.Chain,
      );
      const children = item.children?.length
        ? toMenuData(
            item.children,
            moduleAvailability,
            legacyLocaleKey,
            position,
          )
        : undefined;
      const path = children?.length ? undefined : (item.path ?? undefined);
      const catalogKey = item.path ? encodeURIComponent(item.path) : position;
      return {
        path,
        key: path ?? `catalog-${catalogKey}`,
        name: title,
        locale,
        templateKey: item.templateKey,
        icon: toMenuIcon(item.icon),
        children,
        runtimeMenu: true,
      };
    });
}

export type AppCurrentUser = {
  name?: string;
  userid?: string;
  employeeSession?: { direct: boolean; isBuiltIn: boolean };
  email?: string;
  userName?: string;
  roles?: string[];
  avatar?: string;
};

export type AppInitialState = {
  settings?: Partial<LayoutSettings>;
  currentUser?: AppCurrentUser;
  sessionGeneration?: number;
  currentTenant?: AbpCurrentTenant;
  grantedPolicies?: Record<string, boolean>;
  rolePermissionRevision?: number;
  menuRevision?: number;
  dataScopeVersion?: string;
  settingValues?: Record<string, string>;
  tenantMissing?: boolean;
  loading?: boolean;
  fetchUserInfo?: () => Promise<AppCurrentUser | undefined>;
  settingDrawerOpen?: boolean;
  signalrEnabled?: boolean;
  dataDictionaryTagTypes?: string[];
  moduleAvailability?: ModuleAvailability;
};

type LoginSessionResult =
  | {
      currentUser: AppCurrentUser;
      configuration: AbpApplicationConfiguration;
      shouldChangePassword: boolean;
    }
  | { redirect: string };

let nextSessionGeneration = 0;

async function loadLoginSession(
  includeAccountStatus = true,
): Promise<LoginSessionResult> {
  let redirect = loginPath;
  try {
    const user = await getUserManager().getUser();
    if (!user || user.expired) return { redirect };
    if (user.access_token) redirect = LOGIN_RETRY_PATH;
    const configuration = await getApplicationConfiguration();
    const account = configuration.currentUser;
    if (!account?.isAuthenticated) return { redirect };
    const currentUser: AppCurrentUser = {
      name: account.name || account.email || account.userName || '',
      userid: account.id || '',
      employeeSession: configuration.extraProperties?.employeeSession,
      email: account.email || '',
      userName: account.userName || '',
      roles: account.roles || [],
    };
    try {
      const avatar = await getMyAvatarInfo();
      currentUser.avatar = avatar.avatarUrl || undefined;
    } catch {}
    let shouldChangePassword = false;
    if (includeAccountStatus) {
      try {
        const status = await getCurrentAccountStatus();
        shouldChangePassword = status.shouldChangePassword;
        currentUser.name =
          status.nickname ||
          account.name ||
          account.userName ||
          account.email ||
          '';
      } catch {}
    }
    return { currentUser, configuration, shouldChangePassword };
  } catch {
    return { redirect };
  }
}

async function fetchUserInfo() {
  const session = await loadLoginSession();
  return 'currentUser' in session ? session.currentUser : undefined;
}

export async function getInitialState(): Promise<AppInitialState> {
  const { location } = history;
  const defaults = {
    settings: defaultSettings as Partial<LayoutSettings>,
    settingDrawerOpen: false,
    fetchUserInfo,
  };
  const subdomain = await syncTenantFromSubdomain();
  if (subdomain.mode === 'missing') {
    if (location.pathname !== '/tenant-not-found') {
      history.replace('/tenant-not-found');
    }
    return { ...defaults, tenantMissing: true };
  }

  if (publicPaths.includes(location.pathname)) {
    return defaults;
  }

  const session = await loadLoginSession(
    !skipPasswordCheckPaths.includes(location.pathname),
  );
  if ('redirect' in session) {
    history.replace(session.redirect);
    return defaults;
  }
  if (session.shouldChangePassword) history.replace(forceChangePasswordPath);

  const { currentUser, configuration } = session;
  return {
    ...defaults,
    sessionGeneration: ++nextSessionGeneration,
    dataScopeVersion: configuration.extraProperties?.dataScopeVersion,
    currentUser,
    currentTenant: configuration.currentTenant,
    grantedPolicies: configuration.auth?.grantedPolicies,
    settingValues: configuration.setting?.values,
    signalrEnabled: configuration.extraProperties?.signalr?.enabled !== false,
    dataDictionaryTagTypes:
      configuration.extraProperties?.dataDictionaryTagTypes,
    moduleAvailability: configuration.extraProperties?.modules,
  };
}

export const layout: RunTimeLayoutConfig = ({
  initialState,
  setInitialState,
}) => {
  const settings = initialState?.settings;
  const breadcrumbProps = { minLength: 1, 'aria-label': '页面标题' };
  const accountName =
    initialState?.currentUser?.name || initialState?.currentUser?.userName;
  return {
    menu: {
      locale: true,
      params: {
        user: initialState?.currentUser?.userid ?? '',
        tenant: initialState?.currentTenant?.id ?? 'host',
        moduleVersion: initialState?.moduleAvailability?.version,
        rolePermissionRevision: initialState?.rolePermissionRevision ?? 0,
        menuRevision: initialState?.menuRevision ?? 0,
      },
      request: async () => {
        const res = await getMyMenu();
        return toMenuData(res.items, initialState?.moduleAvailability);
      },
    },
    menuDataRender: (items) =>
      items.filter((item) => item.runtimeMenu || item.path === '/welcome'),
    menuContentRender: (_, defaultMenu) => renderSidebarMenu(defaultMenu),
    breadcrumbProps,
    breadcrumbRender: (items) => {
      const path = history.location.pathname.replace(/\/$/, '');
      const page = routeRegistry.find((entry) => entry.path === path);
      if (!page?.parent || !page.help) return items?.slice(-1) ?? [];
      return pageBreadcrumb(
        page.parent,
        items?.at(-1)?.title ?? page.title,
        page.help,
      ).items;
    },
    menuItemRender: (item, dom, { isMobile, formatMessage, menu }) => {
      if (item.path) {
        const label =
          item.locale && menu?.locale !== false && formatMessage
            ? formatMessage({ id: item.locale, defaultMessage: item.name })
            : item.name;
        return (
          <NavLink
            to={item.path}
            aria-label={label}
            end
            onClick={isMobile ? item.onClick : undefined}
          >
            {dom}
          </NavLink>
        );
      }
      return dom;
    },
    actionsRender: () => {
      const localeEnabled =
        (initialState?.settings as { locale?: boolean })?.locale !== false;
      const tenant = initialState?.currentTenant;
      const loggedIn = !!initialState?.currentUser?.userid;
      return [
        <RuntimeStatus key="runtime" />,
        tenant?.isAvailable ? (
          <Tag key="tenant" color="blue">
            <span
              className="admin-tenant-name"
              title={tenant.name ?? undefined}
            >
              {tenant.name}
            </span>
          </Tag>
        ) : (
          <Tag key="tenant">Host</Tag>
        ),
        loggedIn && <NotificationBell key="notification" />,
        <VersionDropdown key="version" />,
        localeEnabled && <LangDropdown key="lang" />,
      ].filter(Boolean);
    },
    avatarProps: {
      src: initialState?.currentUser?.avatar,
      title: accountName && (
        <span className="admin-account-name" title={accountName}>
          {accountName}
        </span>
      ),
      render: (_, avatarChildren) => (
        <AvatarDropdown>{avatarChildren}</AvatarDropdown>
      ),
    },
    onPageChange: () => {
      const { location } = history;
      if (initialState?.tenantMissing) {
        if (location.pathname !== '/tenant-not-found') {
          history.replace('/tenant-not-found');
        }
        return;
      }
      if (
        !initialState?.currentUser &&
        !publicPaths.includes(location.pathname) &&
        !skipPasswordCheckPaths.includes(location.pathname)
      ) {
        history.replace(loginPath);
      }
    },
    ErrorBoundary,
    menuHeaderRender: undefined,
    unAccessible: <CurrentPageAccess />,
    childrenRender: (children) => {
      return (
        <>
          <CurrentPageAccess>{children}</CurrentPageAccess>
          <SettingDrawer
            disableUrlParams
            enableDarkTheme
            collapse={initialState?.settingDrawerOpen}
            onCollapseChange={(open) => {
              setInitialState((s) => ({
                ...s,
                settingDrawerOpen: open,
              }));
            }}
            settings={initialState?.settings}
            onSettingChange={(settings) => {
              setInitialState((s) => ({
                ...s,
                settings,
              }));
            }}
          />
        </>
      );
    },
    ...settings,
  };
};

export const request: RequestConfig = {
  baseURL: '',
  timeout: 300_000,
  ...errorConfig,
};

function RequestFeedback() {
  const app = AntdApp.useApp();
  useLayoutEffect(() => bindRequestFeedback(app), [app]);
  return null;
}

export function innerProvider(container: ReactNode) {
  return (
    <>
      <RequestFeedback />
      {container}
    </>
  );
}

export function rootContainer(container: ReactNode) {
  return (
    <>
      <a className="skip-link" href="#app-main">
        跳到主内容
      </a>
      <OfflineBanner />
      <ErrorBoundary>
        <QueryClientProvider client={queryClient}>
          {container}
        </QueryClientProvider>
      </ErrorBoundary>
      <CookieConsent />
    </>
  );
}
