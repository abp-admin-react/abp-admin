import { type MenuDataItem, RouteContext } from '@ant-design/pro-components';
import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { ConfigProvider } from 'antd';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { pageBreadcrumb } from '@/components/PageHelp';
import { listEntryKey } from '@/components/table/listHistory';
import { queryClient } from '@/queryClient';
import WorkspaceTabs from './index';

const { push, replace } = vi.hoisted(() => ({
  push: vi.fn(),
  replace: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  history: { push, replace },
  useLocation: () => ({
    pathname: window.location.pathname,
    search: window.location.search,
    hash: window.location.hash,
    key: window.history.state.key,
    state: window.history.state.usr,
  }),
  useIntl: () => ({
    formatMessage: ({ defaultMessage }: { defaultMessage: string }) =>
      defaultMessage,
  }),
}));

const home = '/welcome';
const members = '/administration/members';
const jobs = '/system/scheduled-jobs';
const sessions = '/administration/identity/sessions';
const logs = '/administration/identity/security-logs';
const menu = [
  { path: home, name: '工作台' },
  { path: members, name: '会员管理' },
  { path: jobs, name: '定时任务' },
  {
    templateKey: 'openiddict',
    name: '登录与安全',
    children: [
      { templateKey: 'identity-sessions', path: sessions, name: '登录会话' },
      { templateKey: 'identity-security-logs', path: logs, name: '登录记录' },
    ],
  },
];

function page(
  href: string,
  menuData: MenuDataItem[] = menu,
  key = `visit-${href}`,
) {
  window.history.replaceState({ key }, '', href);
  return (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <RouteContext.Provider value={{ menuData }}>
        <WorkspaceTabs>
          <span>内容 {href}</span>
        </WorkspaceTabs>
      </RouteContext.Provider>
    </ConfigProvider>
  );
}

function tab(name: string) {
  return screen.getByRole('tab', { name });
}

function tabActions(name: string) {
  const item = tab(name).parentElement;
  if (!item) throw new Error(name);
  return within(item);
}

beforeEach(() => {
  vi.clearAllMocks();
});
afterEach(() => {
  window.history.replaceState(null, '', '/');
});

it('固定工作台，每页一个标签，回到最近一次定位且只渲染当前内容', () => {
  const view = render(page(members));
  expect(tabActions('工作台').queryByRole('button')).toBeNull();
  const link = `${members}?memberId=2#details`;
  view.rerender(page(link));
  view.rerender(page(jobs));
  expect(screen.getAllByRole('tab')).toHaveLength(3);
  expect(screen.getAllByRole('tabpanel', { hidden: true })).toHaveLength(1);
  expect(screen.queryByText(`内容 ${link}`)).toBeNull();
  expect(tab('定时任务')).toHaveAttribute('aria-selected', 'true');
  fireEvent.click(tab('会员管理'));
  expect(push).toHaveBeenCalledWith(link, { listEntryKey: `visit-${link}` });
  window.history.replaceState(
    { key: 'new', usr: push.mock.calls[0][1] },
    '',
    link,
  );
  expect(listEntryKey()).toBe(`visit-${link}`);
});

it('相同地址独立进入时重建内容，页内切换详情时保留列表', () => {
  const view = render(page(members));
  const before = screen.getByText(`内容 ${members}`);
  view.rerender(page(members, menu, 'second'));
  const second = screen.getByText(`内容 ${members}`);
  expect(second).not.toBe(before);
  view.rerender(page(`${members}?detail=2`, menu, 'third'));
  expect(screen.getByText(`内容 ${members}?detail=2`)).toBe(second);
  expect(screen.getAllByRole('tab')).toHaveLength(2);
});

it('关闭当前标签时优先选右侧，末尾选左侧，关闭其他标签不发起导航', () => {
  const view = render(page(members));
  view.rerender(page(jobs));
  view.rerender(page(sessions));
  view.rerender(page(jobs));
  fireEvent.click(
    tabActions('定时任务').getByRole('button', { name: '关闭标签' }),
  );
  expect(replace).toHaveBeenCalledWith(sessions, {
    listEntryKey: `visit-${sessions}`,
  });
  view.rerender(page(sessions));
  expect(screen.queryByRole('tab', { name: '定时任务' })).toBeNull();
  fireEvent.click(
    tabActions('登录与安全').getByRole('button', { name: '关闭标签' }),
  );
  expect(replace).toHaveBeenLastCalledWith(members, {
    listEntryKey: `visit-${members}`,
  });
  view.rerender(page(members));
  view.rerender(page(jobs));
  fireEvent.click(screen.getByRole('button', { name: '关闭其他' }));
  expect(screen.queryByRole('tab', { name: '会员管理' })).toBeNull();
  expect(screen.getAllByRole('tab')).toHaveLength(2);
  expect(replace).toHaveBeenCalledTimes(2);
  expect(push).not.toHaveBeenCalled();
});

it('含工作台最多 20 项，重访不改变首次打开顺序，淘汰后可重新打开', () => {
  const many = Array.from({ length: 21 }, (_, index) => ({
    path: `/page-${index + 1}`,
    name: `页面${index + 1}`,
  }));
  const items = [...menu, ...many];
  const view = render(page(home, items));
  const open = (url: string) => view.rerender(page(url, items));
  for (const item of many.slice(0, 19)) open(item.path);
  expect(screen.getAllByRole('tab')).toHaveLength(20);
  open('/page-1?version=2');
  expect(tab('页面1')).toHaveAttribute('aria-selected', 'true');
  open('/page-20');
  expect(screen.queryByRole('tab', { name: '页面1' })).toBeNull();
  expect(tab('页面2')).toBeVisible();
  expect(tab('页面20')).toHaveAttribute('aria-selected', 'true');
  open('/page-1');
  expect(screen.queryByRole('tab', { name: '页面2' })).toBeNull();
  expect(tab('页面1')).toHaveAttribute('aria-selected', 'true');
  expect(tabActions('工作台').queryByRole('button')).toBeNull();
  expect(screen.getAllByRole('tab')).toHaveLength(20);
  open('/account/center');
  expect(screen.getAllByRole('tab')).toHaveLength(20);
  expect(tab('个人中心')).toHaveAttribute('aria-selected', 'true');
  open(home);
  expect(screen.queryByRole('tab', { name: '个人中心' })).toBeNull();
  expect(screen.queryByRole('tab', { name: '页面3' })).toBeNull();
  expect(screen.getAllByRole('tab')).toHaveLength(19);
  expect(screen.getAllByRole('tabpanel', { hidden: true })).toHaveLength(1);
  expect(push).not.toHaveBeenCalled();
  expect(replace).not.toHaveBeenCalled();
});

it('仅选中标签在标题后提供独立刷新按钮，工作台可刷新但不能关闭', () => {
  const view = render(page(members));
  view.rerender(page(jobs));
  const refresh = screen.getByRole('button', { name: '刷新当前页' });
  const close = tabActions('定时任务').getByRole('button', {
    name: '关闭标签',
  });
  expect(tab('定时任务').nextElementSibling).toBe(refresh);
  expect(refresh).toHaveAttribute('title', '刷新当前页');
  expect(refresh.nextElementSibling).toBe(close);
  expect(refresh.closest('[role="tab"]')).toBeNull();
  expect(refresh.parentElement?.closest('button')).toBeNull();

  view.rerender(page(home));
  const homeRefresh = screen.getByRole('button', { name: '刷新当前页' });
  expect(tab('工作台').nextElementSibling).toBe(homeRefresh);
  expect(
    tabActions('工作台').queryByRole('button', { name: '关闭标签' }),
  ).toBeNull();
  expect(
    tabActions('定时任务').getByRole('button', { name: '关闭标签' }),
  ).toBeVisible();
});

it('刷新只重建当前页，保留其他页签、查询地址、浏览器历史及刷新按钮焦点', () => {
  const view = render(page(members));
  const url = `${jobs}?name=preview#list`;
  view.rerender(page(url));
  const before = screen.getByText(`内容 ${url}`);
  const previous = tab('会员管理');
  const state = window.history.state;
  const refresh = screen.getByRole('button', { name: '刷新当前页' });
  refresh.focus();
  fireEvent.click(refresh);
  expect(refresh).toHaveFocus();
  expect(screen.getByText(`内容 ${url}`)).not.toBe(before);
  expect(tab('会员管理')).toBe(previous);
  expect(tab('定时任务')).toHaveAttribute('aria-selected', 'true');
  expect(window.history.state).toEqual(state);
  expect(
    window.location.pathname + window.location.search + window.location.hash,
  ).toBe(url);
  expect(push).not.toHaveBeenCalled();
  expect(replace).not.toHaveBeenCalled();
});

it('切回工作台保留活动筛选，刷新只重查工作台的活动查询', () => {
  const refetch = vi.spyOn(queryClient, 'refetchQueries');
  try {
    const href = `${home}?activity=orders`;
    const view = render(page(href));
    view.rerender(page(jobs));
    fireEvent.click(tab('工作台'));
    expect(push).toHaveBeenCalledWith(href, { listEntryKey: `visit-${href}` });
    view.rerender(page(href));
    fireEvent.click(screen.getByRole('button', { name: '刷新当前页' }));
    expect(refetch).toHaveBeenCalledExactlyOnceWith({
      queryKey: ['workbench'],
      type: 'active',
    });
    expect(tab('定时任务')).toBeVisible();
  } finally {
    refetch.mockRestore();
  }
});

it('登录分栏共用一个标签，撤权后旧地址无法通过标签恢复', () => {
  const view = render(page(sessions));
  view.rerender(page(logs));
  view.rerender(page(members));
  expect(screen.getAllByRole('tab')).toHaveLength(3);
  fireEvent.click(tab('登录与安全'));
  expect(push).toHaveBeenCalledWith(logs, { listEntryKey: `visit-${logs}` });
  const restricted = menu.map((node) =>
    node.children ? { ...node, children: node.children.slice(0, 1) } : node,
  );
  view.rerender(page(members, restricted));
  expect(screen.queryByRole('tab', { name: '登录与安全' })).toBeNull();
  view.rerender(page(members));
  expect(screen.queryByRole('tab', { name: '登录与安全' })).toBeNull();
});

it('与侧栏一致，已隐藏的子菜单不拆开登录与安全', () => {
  const grouped = menu.map((node) =>
    node.children
      ? {
          ...node,
          children: [
            ...node.children,
            { templateKey: 'disabled', path: '/hidden', hideInMenu: true },
          ],
        }
      : node,
  );
  const view = render(page(sessions, grouped));
  view.rerender(page(logs, grouped));
  expect(screen.getAllByRole('tab')).toHaveLength(2);
  expect(tab('登录与安全')).toHaveAttribute('aria-selected', 'true');
});

it('隐藏地址不留快捷入口，强制改密不显示工作标签', () => {
  const hidden = menu.map((node) => ({
    ...node,
    hideInMenu: node.path === jobs,
  }));
  const view = render(page(jobs, hidden));
  expect(tab('定时任务')).toHaveAttribute('aria-selected', 'true');
  view.rerender(page(members, hidden));
  expect(screen.queryByRole('tab', { name: '定时任务' })).toBeNull();
  view.rerender(page('/account/force-change-password'));
  expect(screen.queryByRole('tab')).toBeNull();
  expect(
    screen.getByText('内容 /account/force-change-password'),
  ).toBeInTheDocument();
});

it('标题相同时只在标签栏提供说明，配置子页仍有独立标题与帮助', async () => {
  window.history.replaceState({ key: 'jobs' }, '', jobs);
  const content = (title: string) => (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <RouteContext.Provider value={{ menuData: menu }}>
        <WorkspaceTabs>
          {pageBreadcrumb('运维', title, `${title}帮助`).items[0].title}
        </WorkspaceTabs>
      </RouteContext.Provider>
    </ConfigProvider>
  );
  const view = render(content('定时任务'));
  expect(screen.getAllByText('定时任务')).toHaveLength(1);
  const button = within(screen.getByRole('tablist')).getByRole('button', {
    name: '页面说明',
  });
  fireEvent.click(button);
  await waitFor(() =>
    expect(button).toHaveAccessibleDescription('定时任务帮助'),
  );
  view.rerender(content('调度配置'));
  expect(screen.queryByText('定时任务帮助')).toBeNull();
  const panel = within(screen.getByRole('tabpanel'));
  expect(panel.getByText('调度配置')).toBeVisible();
  expect(panel.getByRole('button', { name: '页面说明' })).toBeVisible();
});
