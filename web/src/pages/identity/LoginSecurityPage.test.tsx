import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { beforeEach, expect, it, vi } from 'vitest';
import { querySecurityLogs, querySessions } from '@/abp/identityAdmin';
import { getSettingGroups, setSettingValues } from '@/abp/settingUi';
import SecurityLogs, { SecurityLogList } from './security-logs';
import Sessions, { SessionList } from './sessions';

const sessions = '/administration/identity/sessions';
const logs = '/administration/identity/security-logs';
let paths: Set<string>;
let access: Record<string, boolean>;
let location: { pathname: string; search: string };

vi.mock('@umijs/max', () => ({
  useAccess: () => access,
  useLocation: () => location,
  Link: ({ to, children }: { to: string; children: React.ReactNode }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock('@/hooks/useMenuPaths', () => ({ useMenuPaths: () => paths }));
vi.mock('@/abp/identityAdmin', () => ({
  querySecurityLogs: vi.fn(),
  querySessions: vi.fn(),
}));
vi.mock('@/abp/settingUi', async (original) => ({
  ...(await original<typeof import('@/abp/settingUi')>()),
  getSettingGroups: vi.fn(),
  setSettingValues: vi.fn(),
}));
vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({
    children,
    title,
  }: React.PropsWithChildren<{ title: string }>) => (
    <main>
      <h1>{title}</h1>
      {children}
    </main>
  ),
}));

beforeEach(() => {
  vi.clearAllMocks();
  access = {};
  paths = new Set([logs, sessions]);
  vi.mocked(querySessions).mockResolvedValue({ items: [], totalCount: 0 });
  vi.mocked(querySecurityLogs).mockResolvedValue({ items: [], totalCount: 0 });
  vi.mocked(getSettingGroups).mockResolvedValue([
    {
      groupName: 'Account',
      settingInfos: [
        {
          name: 'AbpAdmin.Identity.PreventConcurrentLoginMode',
          displayName: '并发登录',
          properties: { Group2: 'Session', Type: 'text' },
          value: 'Disabled',
        },
        {
          name: 'AbpAdmin.Account.ExternalLogin.GitHub.Enabled',
          displayName: '启用 GitHub',
          properties: { Group2: 'ExternalLogin', Type: 'checkbox' },
          value: 'false',
        },
        {
          name: 'AbpAdmin.Account.ExternalLogin.GitHub.ClientId',
          displayName: '客户端 ID',
          properties: { Group2: 'ExternalLogin', Type: 'text' },
          value: 'client1',
        },
        {
          name: 'AbpAdmin.Account.ExternalLogin.Google.Enabled',
          displayName: '启用 Google',
          properties: { Group2: 'ExternalLogin', Type: 'checkbox' },
          value: 'true',
        },
      ],
    },
  ]);
});

function visit(pathname: string, search = '') {
  location = { pathname, search };
  return render(
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <App>{pathname === sessions ? <Sessions /> : <SecurityLogs />}</App>
    </ConfigProvider>,
  );
}

it.each([
  ['登录日志', 'userName', 'alex+test@example.cn'],
  ['在线会话', 'userId', '3dd2952d-1b81-4a8e-b8d0-6e47b8f2eff2'],
] as const)('%s 的员工限制始终排在手动列条件之前', async (_, field, value) => {
  const session = field === 'userId';
  const query = session
    ? vi.mocked(querySessions)
    : vi.mocked(querySecurityLogs);
  const scope = { field, join: 'and', conditions: [{ op: 'eq', value }] };
  render(
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <App>
        {session ? (
          <SessionList employeeId={value} />
        ) : (
          <SecurityLogList loginName={value} />
        )}
      </App>
    </ConfigProvider>,
  );
  await waitFor(() =>
    expect(query.mock.lastCall?.[0].filters).toEqual([scope]),
  );
  fireEvent.click(screen.getByRole('button', { name: /^筛\s*选$/ }));
  fireEvent.change(await screen.findByLabelText('客户端'), {
    target: { value: 'mobile' },
  });
  fireEvent.click(screen.getByText('应用筛选'));
  await waitFor(() =>
    expect(query.mock.lastCall?.[0].filters).toEqual([
      scope,
      {
        field: 'clientId',
        join: 'and',
        conditions: [{ op: 'contains', value: 'mobile' }],
      },
    ]),
  );
  fireEvent.click(screen.getByText('清空筛选'));
  await waitFor(() =>
    expect(query.mock.lastCall?.[0].filters).toEqual([scope]),
  );
});

it('登录与安全从带尾斜杠的日志地址进入时仍匹配当前分栏', async () => {
  access = { canManageSecurityLogs: true };
  visit(`${logs}/`);
  expect(screen.getByRole('heading', { name: '登录记录' })).toBeVisible();
  await waitFor(() => expect(querySecurityLogs).toHaveBeenCalledOnce());
  expect(vi.mocked(querySecurityLogs).mock.lastCall?.[0].filters).toEqual([]);
});

it('会话按昵称识别，重名时复制所选员工 ID，缺少昵称的会话仍可定位', async () => {
  access = { canManageSessions: true };
  const ids = [
    '82d74446-c90f-4663-8357-99502ff4f792',
    '917f14d2-e21d-4ac7-ba67-f9930661f51f',
    '5b153888-e56a-43f3-b216-04bcf6dd0461',
  ];
  vi.mocked(querySessions).mockResolvedValue({
    totalCount: ids.length,
    items: ids.map((userId, i) => ({
      id: String(i),
      sessionId: `test-session-${i}`,
      userId,
      userDisplayName: i === 2 ? null : '同名员工',
      signedIn: '2026-02-02T00:00:00Z',
    })),
  });
  const writeText = vi.fn().mockResolvedValue(undefined);
  const previous = Object.getOwnPropertyDescriptor(navigator, 'clipboard');
  Object.defineProperty(navigator, 'clipboard', {
    configurable: true,
    value: { writeText },
  });
  try {
    visit(sessions);
    const rows = await screen.findAllByRole('row', { name: /同名员工/ });
    expect(rows).toHaveLength(2);
    expect(
      screen.getByRole('columnheader', { name: /员工昵称/ }),
    ).toBeVisible();
    expect(screen.queryByText(ids[1])).toBeNull();
    expect(screen.getByText('未设置昵称')).toBeVisible();
    expect(screen.queryByText('撤销')).toBeNull();
    fireEvent.click(
      within(rows[1]).getByRole('button', { name: '复制员工 ID（同名员工）' }),
    );
    await within(rows[1]).findByRole('button', {
      name: '已复制员工 ID（同名员工）',
    });
    expect(writeText).toHaveBeenCalledExactlyOnceWith(ids[1]);
  } finally {
    if (previous) Object.defineProperty(navigator, 'clipboard', previous);
    else Reflect.deleteProperty(navigator, 'clipboard');
  }
});

it('原会话地址可切换到日志及策略，未打开的内容不取数', async () => {
  access = {
    canManageSessions: true,
    canManageSecurityLogs: true,
    canManageSettings: true,
  };
  visit(sessions);
  expect(screen.getByRole('link', { name: '登录记录' })).toHaveAttribute(
    'href',
    logs,
  );
  expect(screen.getByRole('link', { name: '登录策略' })).toHaveAttribute(
    'href',
    `${logs}?settings=policy`,
  );
  await waitFor(() => expect(querySessions).toHaveBeenCalledOnce());
  expect(vi.mocked(querySessions).mock.lastCall?.[0].filters).toEqual([]);
  expect(querySecurityLogs).not.toHaveBeenCalled();
  expect(getSettingGroups).not.toHaveBeenCalled();
});

it('只有日志权限时，旧策略链接只读取日志，菜单未开放的会话不显示', async () => {
  access = { canManageSessions: true, canManageSecurityLogs: true };
  paths.delete(sessions);
  visit(logs, '?settings=policy');
  expect(screen.getByRole('heading', { name: '登录记录' })).toBeVisible();
  expect(screen.queryByRole('navigation')).toBeNull();
  await waitFor(() => expect(querySecurityLogs).toHaveBeenCalledOnce());
  expect(querySessions).not.toHaveBeenCalled();
  expect(getSettingGroups).not.toHaveBeenCalled();
});

it('仅策略权限不查询日志，显示配置状态，保存范围限定在展开的组', async () => {
  access = { canManageSettings: true, canUpdateSettings: true };
  visit(logs);
  expect(screen.getByRole('heading', { name: '登录策略' })).toBeVisible();
  expect(await screen.findByText('不限制并发')).toBeVisible();
  expect(screen.getByText('GitHub 登录')).toBeVisible();
  expect(screen.getByText('Google 登录')).toBeVisible();
  expect(screen.queryByDisplayValue('client1')).toBeNull();
  expect(screen.queryByLabelText('并发登录')).toBeNull();
  fireEvent.click(screen.getByText('登录会话'));
  await screen.findByLabelText('并发登录');
  fireEvent.click(screen.getByRole('button', { name: /保\s*存/ }));
  await waitFor(() =>
    expect(setSettingValues).toHaveBeenCalledExactlyOnceWith({
      'AbpAdmin.Identity.PreventConcurrentLoginMode': 'Disabled',
    }),
  );
  expect(querySessions).not.toHaveBeenCalled();
  expect(querySecurityLogs).not.toHaveBeenCalled();
});

it('套餐未开放时通过旧地址也不发起会话查询', () => {
  access = { canManageSessions: true };
  paths.delete(sessions);
  visit(sessions);
  expect(screen.getByText('当前菜单未开放此项')).toBeVisible();
  expect(querySessions).not.toHaveBeenCalled();
});
