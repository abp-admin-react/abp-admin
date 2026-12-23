import { EllipsisOutlined, ReloadOutlined } from '@ant-design/icons';
import { type MenuDataItem, RouteContext } from '@ant-design/pro-components';
import { history, useIntl, useLocation } from '@umijs/max';
import { Button, Tabs } from 'antd';
import {
  cloneElement,
  type PropsWithChildren,
  type ReactNode,
  useContext,
  useLayoutEffect,
  useMemo,
  useState,
} from 'react';
import { WorkspaceHelp } from '@/components/PageHelp';
import { listEntryKey } from '@/components/table/listHistory';
import { routeRegistry } from '@/pages/menus/routeRegistry';
import { queryClient } from '@/queryClient';
import { DEFAULT_LANDING_PATH as home } from '@/utils/redirect';
import { isLoginWorkspace } from '../SidebarMenu';
import './index.less';

type OpenPage = {
  key: string;
  path: string;
  href: string;
  entry: string;
  instance: string;
};

const maxTabs = 20;
const workbench: OpenPage = {
  key: home,
  path: home,
  href: home,
  entry: '',
  instance: '',
};

function visit(opened: OpenPage[], page: OpenPage, include = true) {
  const next = opened.slice();
  const index = next.findIndex((item) => item.key === page.key);
  if (index >= 0) next[index] = page;
  else {
    if (next.length >= maxTabs) next.splice(1, 1);
    if (include) next.push(page);
  }
  return next;
}

function pagePath(path: string) {
  return path.split(/[?#]/, 1)[0].replace(/\/+$/, '') || '/';
}

export default function WorkspaceTabs({ children }: { children: ReactNode }) {
  const { menuData } = useContext(RouteContext);
  const { formatMessage } = useIntl();
  const location = useLocation();
  const { pathname, search, hash } = location;
  const [opened, setOpened] = useState<OpenPage[]>([workbench]);
  const [refreshVersion, setRefreshVersion] = useState(0);
  const [helpSlot, setHelpSlot] = useState<HTMLSpanElement | null>(null);

  const pages = useMemo(() => {
    const labels = new Map<string, { key: string; title: string }>();
    function collect(items: MenuDataItem[]) {
      for (const item of items) {
        if (item.hideInMenu) continue;
        const title = item.locale
          ? formatMessage({ id: item.locale, defaultMessage: item.name })
          : item.name;
        if (!item.hideChildrenInMenu && isLoginWorkspace(item)) {
          for (const child of item.children ?? []) {
            if (child.path && !child.hideInMenu)
              labels.set(pagePath(child.path), {
                key: 'login-security',
                title: title || '登录与安全',
              });
          }
        } else if (item.children?.length && !item.hideChildrenInMenu) {
          collect(item.children);
        } else if (item.path && title) {
          const path = pagePath(item.path);
          labels.set(path, { key: path, title });
        }
      }
    }
    collect(menuData ?? []);
    return labels;
  }, [menuData, formatMessage]);

  const path = pagePath(pathname);
  const active = pages.get(path);
  const activeKey = active?.key ?? path;
  const remember = !!active || path === home;
  const href = pathname + search + hash;
  const entry = listEntryKey(location);
  const previousPage = opened.find((item) => item.key === activeKey);
  const instance =
    previousPage && (previousPage.entry === entry || previousPage.href !== href)
      ? previousPage.instance
      : entry;
  const current = useMemo(
    () => ({ path, key: activeKey, href, entry, instance }),
    [path, activeKey, href, entry, instance],
  );
  const visible = useMemo(
    () =>
      opened.filter(
        (page) => page.key === home || pages.get(page.path)?.key === page.key,
      ),
    [opened, pages],
  );
  const tabs = visit(visible, current);

  useLayoutEffect(() => {
    if (visible.length !== opened.length) setOpened(visible);
  }, [visible, opened.length]);

  useLayoutEffect(() => {
    if (current.path !== '/account/force-change-password')
      setOpened((previous) => visit(previous, current, remember));
  }, [remember, current]);

  if (path === '/account/force-change-password') return children;

  function refreshPage() {
    if (activeKey === home) {
      void queryClient.refetchQueries({
        queryKey: ['workbench'],
        type: 'active',
      });
      return;
    }
    setRefreshVersion((version) => version + 1);
  }

  function navigate(page: OpenPage, replace = false) {
    const state = page.entry ? { listEntryKey: page.entry } : undefined;
    if (replace) history.replace(page.href, state);
    else history.push(page.href, state);
  }

  const refreshButton = (
    <Button
      className="workspace-refresh"
      type="text"
      size="small"
      icon={<ReloadOutlined aria-hidden="true" />}
      aria-label="刷新当前页"
      title="刷新当前页"
      onClick={(event) => {
        event.stopPropagation();
        refreshPage();
      }}
    />
  );

  return (
    <Tabs
      aria-label="已打开页面"
      locale={{
        removeAriaLabel: '关闭标签',
        dropdownAriaLabel: '更多已打开页面',
      }}
      more={{ icon: <EllipsisOutlined aria-label="更多已打开页面" /> }}
      className="admin-workspace"
      classNames={{
        header: 'workspace-bar',
        item: 'workspace-tab',
        remove: 'workspace-close',
      }}
      type="editable-card"
      size="small"
      hideAdd
      destroyOnHidden
      animated={false}
      activeKey={activeKey}
      items={tabs.map((page) => {
        const label =
          pages.get(page.path)?.title ??
          routeRegistry.find((route) => route.path === page.path)?.title ??
          (page.path === '/account/center' ? '个人中心' : '当前页面');
        return {
          key: page.key,
          label,
          closable: page.key !== home,
          children: page.key === activeKey && (
            <WorkspaceHelp.Provider
              key={`${instance}:${refreshVersion}`}
              value={{ slot: helpSlot, label }}
            >
              {children}
            </WorkspaceHelp.Provider>
          ),
        };
      })}
      onChange={(key) => {
        const target = tabs.find((page) => page.key === key);
        if (target) navigate(target);
      }}
      onEdit={(key, action) => {
        if (action !== 'remove' || key === home) return;
        const at = tabs.findIndex((page) => page.key === key);
        if (at < 1) return;
        if (key === activeKey) navigate(tabs[at + 1] ?? tabs[at - 1], true);
        setOpened((previous) => previous.filter((page) => page.key !== key));
      }}
      renderTabBar={(props, DefaultTabBar) => (
        <DefaultTabBar {...props}>
          {(node) => {
            if (node.key !== activeKey) return node;
            const { children: parts } = node.props as PropsWithChildren;
            const [title, ...actions] = Array.isArray(parts) ? parts : [parts];
            return cloneElement(
              node,
              undefined,
              title,
              refreshButton,
              ...actions,
            );
          }}
        </DefaultTabBar>
      )}
      tabBarExtraContent={
        <>
          <span ref={setHelpSlot} className="workspace-help" />
          {tabs.length > 2 && (
            <Button
              className="workspace-close-others"
              type="text"
              size="small"
              onClick={() =>
                setOpened((previous) =>
                  previous.filter(
                    (page) => page.key === home || page.key === activeKey,
                  ),
                )
              }
            >
              {path === home ? '关闭全部' : '关闭其他'}
            </Button>
          )}
        </>
      }
    />
  );
}
