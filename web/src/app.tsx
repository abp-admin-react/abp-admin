import {
  type Settings as LayoutSettings,
  type MenuDataItem,
  SettingDrawer,
} from '@ant-design/pro-components';
import { QueryClientProvider } from '@tanstack/react-query';
import type { RequestConfig, RunTimeLayoutConfig } from '@umijs/max';
import { history, Link } from '@umijs/max';
import { App as AntdApp, type notification, Tag } from 'antd';
import dayjs from 'dayjs';
import relativeTime from 'dayjs/plugin/relativeTime';
import React, { useEffect } from 'react';

dayjs.extend(relativeTime);

import { getApplicationConfiguration } from '@/abp/config';
import { getCurrentAccountStatus } from '@/abp/identity';
import { getMyAvatarInfo } from '@/abp/imaging';
import { toMenuIcon } from '@/abp/menuIcons';
import { describeMenuItem, usesPinnedSidebar } from '@/abp/menuPresentation';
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
  IdleSessionWatcher,
  ImpersonationBanner,
  LangDropdown,
  NotificationBell,
  OfflineBanner,
  RealTimeConnection,
  RuntimeStatus,
  VersionDropdown,
} from '@/components';
import renderSidebarMenu from '@/components/PinnedSidebarMenu';
import { ModuleAvailabilityContext } from '@/hooks/useModuleAvailability';
import { queryClient } from '@/queryClient';
import { setNotificationInstance } from '@/requestErrorConfig';
import { isSafeMenuPath, LOGIN_RETRY_PATH } from '@/utils/redirect';
import defaultSettings from '../config/defaultSettings';
import { errorConfig } from './requestErrorConfig';

const loginPath = '/user/login';
const forceChangePasswordPath = '/account/force-change-password';
// OpenIddict uses /Error for a failed authorization before a session exists.
const publicPaths = [
  loginPath,
  '/user/callback',
  '/tenant-not-found',
  '/Error',
];
/** 需要登录但不需要检查密码过期的路径 */
const skipPasswordCheckPaths = [forceChangePasswordPath];

/** 内置翻译随模板标识，管理员标题按原值。目录使用独立键以避免 URL 前缀误展开。 */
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

/** ABP 当前用户：getApplicationConfiguration 映射产物（模板 API.CurrentUser 已随
 * 脚手架演示层删除，此处自持字段清单——以 app.tsx 的 mapped 赋值为准） */
export type AppCurrentUser = {
  name?: string;
  userid?: string;
  email?: string;
  userName?: string;
  roles?: string[];
  access?: 'admin' | 'user';
  avatar?: string;
};

export type AppInitialState = {
  settings?: Partial<LayoutSettings>;
  currentUser?: AppCurrentUser;
  /** Identifies this authenticated bootstrap, including a new login by the same account. */
  sessionGeneration?: number;
  currentTenant?: AbpCurrentTenant;
  grantedPolicies?: Record<string, boolean>;
  /** Triggers a runtime menu reload after this account's role grants change. */
  rolePermissionRevision?: number;
  settingValues?: Record<string, string>;
  tenantMissing?: boolean;
  loading?: boolean;
  fetchUserInfo?: () => Promise<AppCurrentUser | undefined>;
  settingDrawerOpen?: boolean;
  /** 后端 SignalR:Enabled 开关（T3.2），缺省视为 true */
  signalrEnabled?: boolean;
  /** 字典标签色白名单（T3.4，来自 application-configuration 的 extraProperties） */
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
      email: account.email || '',
      userName: account.userName || '',
      roles: account.roles || [],
      access: configuration.auth?.grantedPolicies?.['AbpIdentity.Users']
        ? 'admin'
        : 'user',
    };
    try {
      const avatar = await getMyAvatarInfo();
      currentUser.avatar = avatar.avatarUrl || undefined;
    } catch {
      // An unavailable avatar does not invalidate the authenticated account.
    }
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
      } catch {
        // 账号状态暂不可用时，已验证的会话仍可进入系统。
      }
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
    currentUser,
    currentTenant: configuration.currentTenant,
    grantedPolicies: configuration.auth?.grantedPolicies,
    settingValues: configuration.setting?.values,
    // T3.2：后端 SignalR:Enabled=false 时前端不尝试连接（降级轮询），缺省视为开启
    signalrEnabled: configuration.extraProperties?.signalr?.enabled !== false,
    // T3.4：字典标签色白名单（后端 DataDictionaryTagTypes.All），字典编辑下拉的唯一来源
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
  const pinSidebarMenus = usesPinnedSidebar(settings);
  return {
    // 运行时菜单统一使用服务端的权限、套餐和模块状态结果。
    menu: {
      locale: true,
      params: {
        user: initialState?.currentUser?.userid ?? '',
        tenant: initialState?.currentTenant?.id ?? 'host',
        moduleVersion: initialState?.moduleAvailability?.version,
        rolePermissionRevision: initialState?.rolePermissionRevision ?? 0,
      },
      request: async () => {
        const res = await getMyMenu();
        return toMenuData(res.items, initialState?.moduleAvailability);
      },
    },
    menuDataRender: (items) =>
      items.filter((item) => item.runtimeMenu || item.path === '/welcome'),
    menuContentRender: (_, defaultMenu) =>
      renderSidebarMenu(defaultMenu, pinSidebarMenus),
    // 目录无路由，面包屑只剩当前页时仍用它显示页头标题。
    breadcrumbProps: { minLength: 1 },
    menuItemRender: (item, dom) => {
      if (item.path) {
        return (
          <Link to={item.path} prefetch>
            {dom}
          </Link>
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
        // 版本与时钟：Host 标签左侧。登录页 layout:false，这里不会渲染。
        <RuntimeStatus key="runtime" />,
        tenant?.isAvailable ? (
          <Tag key="tenant" color="blue">
            {tenant.name}
          </Tag>
        ) : (
          <Tag key="tenant">Host</Tag>
        ),
        // T3.5：通知铃铛（所有登录用户可见；数据源是"我的通知"端点，不依赖 Manage 权限）
        loggedIn && <NotificationBell key="notification" />,
        <VersionDropdown key="version" />,
        localeEnabled && <LangDropdown key="lang" />,
      ].filter(Boolean);
    },
    avatarProps: {
      src: initialState?.currentUser?.avatar,
      title:
        initialState?.currentUser?.name || initialState?.currentUser?.userName,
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
    childrenRender: (children) => {
      return (
        <>
          {/* T2.7：模拟登录状态下顶部固定不可关闭的警告条 */}
          <ImpersonationBanner />
          <IdleSessionWatcher />
          <ModuleAvailabilityRefresh
            userId={initialState?.currentUser?.userid}
            version={initialState?.moduleAvailability?.version}
            refresh={async () => {
              const configuration = await getApplicationConfiguration();
              const next = configuration.extraProperties?.modules;
              if (
                !next ||
                !initialState?.sessionGeneration ||
                configuration.currentTenant?.id !==
                  initialState.currentTenant?.id ||
                configuration.currentUser?.id !==
                  initialState?.currentUser?.userid ||
                next.version === initialState?.moduleAvailability?.version
              )
                return;
              setInitialState((current) =>
                current &&
                current.sessionGeneration === initialState.sessionGeneration &&
                current.currentUser?.userid === configuration.currentUser?.id &&
                next.version > (current?.moduleAvailability?.version ?? -1)
                  ? { ...current, moduleAvailability: next }
                  : current,
              );
              void queryClient.invalidateQueries({ queryKey: ['workbench'] });
              void queryClient.invalidateQueries({
                queryKey: ['module-management'],
              });
            }}
          />
          {/* T3.2：登录后建立 SignalR 连接（T3.5 的 ReceiveNotification 等处理器已挂载） */}
          <RealTimeConnection />
          <div id="app-main" tabIndex={-1}>
            <ModuleAvailabilityContext.Provider
              value={initialState?.moduleAvailability}
            >
              {children}
            </ModuleAvailabilityContext.Provider>
          </div>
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

function ModuleAvailabilityRefresh({
  userId,
  version,
  refresh,
}: {
  userId?: string;
  version?: number;
  refresh: () => Promise<void>;
}) {
  useEffect(() => {
    if (!userId || version === undefined) return;
    const onFocus = () => {
      void refresh().catch(() => {});
    };
    window.addEventListener('focus', onFocus);
    return () => window.removeEventListener('focus', onFocus);
  }, [userId, version, refresh]);
  return null;
}

/**
 * 全局请求配置（Umi request = axios）。
 * - baseURL：固定空串 = 当前页同源相对路径（dev 由 proxy.ts 转、生产由 nginx 转）。
 *   可配：'' 或完整 origin；改成后端主机会绕过代理 → CORS 失败 + OIDC Authority 与 API 源不一致。
 *   禁止在此写死 host/port。
 * - timeout：显式 300000ms(5 分钟)，与 nginx /api proxy_read_timeout 300s 对齐。
 *   不写 = axios 默认 0（永不超时，网络挂起时按钮永远转圈）；
 *   调小（如 10s）会误杀财务导出/批量过账等慢接口，调大无意义（nginx 先断）。
 * - 时区：后端 API 收发一律 UTC（ISO 8601 带 Z / Npgsql Timezone=UTC）；
 *   前端仅在展示层用 dayjs 转浏览器本地时区，提交前转回 UTC，不在请求层做时区改写。
 * - 鉴权头、错误弹窗：见 requestErrorConfig.ts。
 */
export const request: RequestConfig = {
  baseURL: '',
  timeout: 300_000,
  ...errorConfig,
};

/** 把 AntdApp.useApp() 的 notification 实例交给非组件层（requestErrorConfig），
 *  静态 notification 不吃 antd App 上下文——每弹一条都会打两条警告（context + message 弃用）。
 *  注入放在 effect 而不是渲染期：渲染期改模块状态是不纯渲染，眼下恰好幂等（StrictMode
 *  双渲染注入同一实例），但这个约束不该留给下一个扩展此桥的人守；挂载前的极早期请求
 *  由 requestErrorConfig 的静态回退兜住。 */
function NotificationInstanceBridge() {
  const { notification: appNotification } = AntdApp.useApp();
  useEffect(() => {
    setNotificationInstance(appNotification as unknown as typeof notification);
  }, [appNotification]);
  return null;
}

export function rootContainer(container: React.ReactNode) {
  return (
    <>
      <a className="skip-link" href="#app-main">
        跳到主内容
      </a>
      <OfflineBanner />
      <ErrorBoundary>
        {/* T3.4：全局唯一的 QueryClientProvider（实例见 src/queryClient.ts），
            工具函数 dictionaryRequest 与 useDictionary 共享同一份缓存 */}
        <AntdApp>
          <NotificationInstanceBridge />
          <QueryClientProvider client={queryClient}>
            {container}
          </QueryClientProvider>
        </AntdApp>
      </ErrorBoundary>
      <CookieConsent />
    </>
  );
}
