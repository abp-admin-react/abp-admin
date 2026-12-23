import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { App } from 'antd';
import { beforeEach, expect, it, vi } from 'vitest';
import TokenManagement from './index';

const mocks = vi.hoisted(() => ({
  access: vi.fn(),
  applications: vi.fn(),
  tokens: vi.fn(),
  authorizations: vi.fn(),
}));

vi.mock('@umijs/max', () => ({
  useSearchParams: () => [new URLSearchParams(location.search), vi.fn()],
  useAccess: mocks.access,
}));
vi.mock('@/abp/openIddictApplications', () => ({
  queryOpenIddictApplications: mocks.applications,
}));
vi.mock('@/abp/openIddictTokens', async (actual) => ({
  ...(await actual<typeof import('@/abp/openIddictTokens')>()),
  pruneOpenIddictTokens: vi.fn(),
  revokeOpenIddictAuthorization: vi.fn(),
  revokeOpenIddictToken: vi.fn(),
  revokeOpenIddictTokensBySubject: vi.fn(),
}));
vi.mock('@/abp/gridQuery', async (actual) => ({
  ...(await actual<typeof import('@/abp/gridQuery')>()),
  postGridQuery: (url: string, grid: unknown) =>
    url.endsWith('/query-tokens')
      ? mocks.tokens(grid)
      : mocks.authorizations(grid),
}));

beforeEach(() => {
  vi.resetAllMocks();
  for (const fn of [mocks.applications, mocks.tokens, mocks.authorizations]) {
    fn.mockResolvedValue({ items: [], totalCount: 0 });
  }
});

it('令牌和授权显示用户名称，复制保留原始主体，客户端和空主体不冒充用户', async () => {
  const subject = 'bcde0001-1234-4321-8123-12345678abcd';
  mocks.access.mockReturnValue({ canManageOpenIddictTokens: true });
  mocks.tokens.mockResolvedValue({
    items: [
      {
        id: 'token',
        subject,
        userDisplayName: '运营小周',
        type: 'urn:openiddict:params:oauth:token-type:authorization_code',
        status: 'redeemed',
      },
      { id: 'client', subject: 'worker-client' },
      { id: 'anonymous', subject: null },
    ],
    totalCount: 3,
  });
  mocks.authorizations.mockResolvedValue({
    items: [{ id: 'auth', subject, userDisplayName: '运营小周' }],
    totalCount: 1,
  });
  const writeText = vi.fn().mockResolvedValue(undefined);
  const previous = Object.getOwnPropertyDescriptor(navigator, 'clipboard');
  Object.defineProperty(navigator, 'clipboard', {
    configurable: true,
    value: { writeText },
  });
  try {
    render(
      <App>
        <TokenManagement />
      </App>,
    );
    expect(await screen.findByText('运营小周')).toBeVisible();
    expect(screen.getByText('授权码')).toHaveAttribute(
      'title',
      'urn:openiddict:params:oauth:token-type:authorization_code',
    );
    expect(screen.getByText('已兑换')).toHaveAttribute('title', 'redeemed');
    expect(screen.queryByText(subject)).toBeNull();
    expect(
      screen.getAllByRole('button', { name: /^复制用户 ID/ }),
    ).toHaveLength(2);
    fireEvent.click(
      screen.getByRole('button', { name: '复制用户 ID（worker-client）' }),
    );
    await screen.findByRole('button', {
      name: '已复制用户 ID（worker-client）',
    });
    expect(writeText).toHaveBeenCalledExactlyOnceWith('worker-client');
    fireEvent.click(
      screen.getByRole('button', { name: '复制用户 ID（运营小周）' }),
    );
    await screen.findByRole('button', { name: '已复制用户 ID（运营小周）' });
    expect(writeText).toHaveBeenLastCalledWith(subject);
    fireEvent.click(screen.getByRole('tab', { name: '授权' }));
    fireEvent.click(
      await screen.findByRole('button', { name: '复制用户 ID（运营小周）' }),
    );
    await screen.findByRole('button', { name: '已复制用户 ID（运营小周）' });
    expect(writeText).toHaveBeenNthCalledWith(3, subject);
  } finally {
    if (previous) Object.defineProperty(navigator, 'clipboard', previous);
    else Reflect.deleteProperty(navigator, 'clipboard');
  }
});

it('只授权令牌与授权页面时，读取两个列表而不查询应用目录', async () => {
  mocks.access.mockReturnValue({ canManageOpenIddictTokens: true });
  render(
    <App>
      <TokenManagement />
    </App>,
  );
  await waitFor(() => expect(mocks.tokens).toHaveBeenCalled());
  expect(screen.queryByRole('combobox', { name: '应用' })).toBeNull();
  fireEvent.click(screen.getByRole('tab', { name: '授权' }));
  await waitFor(() => expect(mocks.authorizations).toHaveBeenCalled());
  expect(mocks.applications).not.toHaveBeenCalled();
});

it('同时具备应用权限时提供应用筛选', async () => {
  mocks.access.mockReturnValue({
    canManageOpenIddictTokens: true,
    canManageOpenIddictApplications: true,
  });
  render(
    <App>
      <TokenManagement />
    </App>,
  );
  expect(mocks.applications).not.toHaveBeenCalled();
  fireEvent.click(screen.getByRole('button', { name: '限定范围' }));
  await waitFor(() => expect(mocks.applications).toHaveBeenCalledOnce());
  expect(screen.getByRole('combobox', { name: '应用' })).toBeTruthy();
});

it('切换到授权并重开范围只恢复已提交的用户 ID，重置后同步清空', async () => {
  mocks.access.mockReturnValue({ canManageOpenIddictTokens: true });
  render(
    <App>
      <TokenManagement />
    </App>,
  );
  fireEvent.click(screen.getByRole('button', { name: '限定范围' }));
  fireEvent.change(screen.getByLabelText('用户 ID'), {
    target: { value: 'subject-123' },
  });
  fireEvent.click(screen.getByRole('button', { name: /查\s*询/ }));
  await waitFor(() =>
    expect(mocks.tokens).toHaveBeenLastCalledWith(
      expect.objectContaining({
        filters: [
          {
            field: 'subject',
            join: 'and',
            conditions: [{ op: 'eq', value: 'subject-123' }],
          },
        ],
      }),
    ),
  );
  fireEvent.change(screen.getByLabelText('用户 ID'), {
    target: { value: '未提交' },
  });
  fireEvent.click(screen.getByRole('tab', { name: '授权' }));
  await waitFor(() =>
    expect(mocks.authorizations).toHaveBeenLastCalledWith(
      expect.objectContaining({
        filters: [
          {
            field: 'subject',
            join: 'and',
            conditions: [{ op: 'eq', value: 'subject-123' }],
          },
        ],
      }),
    ),
  );
  fireEvent.click(screen.getByRole('button', { name: '收起范围' }));
  fireEvent.click(screen.getByRole('button', { name: '限定范围' }));
  expect(screen.getByLabelText('用户 ID')).toHaveValue('subject-123');
  fireEvent.click(screen.getByRole('button', { name: /重\s*置/ }));
  await waitFor(() =>
    expect(mocks.authorizations).toHaveBeenLastCalledWith(
      expect.objectContaining({ filters: [] }),
    ),
  );
  expect(screen.getByLabelText('用户 ID')).toHaveValue('');
});

it('按应用查询后失去应用目录权限，隐藏的条件也会移除', async () => {
  mocks.access.mockReturnValue({
    canManageOpenIddictTokens: true,
    canManageOpenIddictApplications: true,
  });
  mocks.applications.mockResolvedValue({
    items: [{ id: 'app-a', clientId: '演示应用' }],
    totalCount: 1,
  });
  const tree = () => (
    <App>
      <TokenManagement />
    </App>
  );
  const view = render(tree());
  fireEvent.click(screen.getByRole('button', { name: '限定范围' }));
  fireEvent.mouseDown(screen.getByRole('combobox', { name: '应用' }));
  fireEvent.click(await screen.findByText('演示应用'));
  fireEvent.click(screen.getByRole('button', { name: /查\s*询/ }));
  await waitFor(() =>
    expect(mocks.tokens).toHaveBeenLastCalledWith(
      expect.objectContaining({
        filters: [
          {
            field: 'applicationId',
            join: 'and',
            conditions: [{ op: 'eq', value: 'app-a' }],
          },
        ],
      }),
    ),
  );
  fireEvent.click(screen.getByRole('button', { name: '收起范围' }));
  expect(screen.getByText('应用 演示应用')).toHaveAttribute('title', 'app-a');
  fireEvent.click(screen.getByRole('button', { name: '限定范围' }));
  expect(screen.getByRole('combobox', { name: '应用' })).toBeVisible();
  expect(screen.getByText('演示应用')).toBeVisible();
  mocks.access.mockReturnValue({ canManageOpenIddictTokens: true });
  view.rerender(tree());
  expect(screen.queryByText('应用 演示应用')).toBeNull();
  expect(screen.queryByRole('combobox', { name: '应用' })).toBeNull();
  await waitFor(() =>
    expect(mocks.tokens).toHaveBeenLastCalledWith(
      expect.objectContaining({ filters: [] }),
    ),
  );
});

it('重置共享筛选同时清空用户 ID 输入框和列表查询条件', async () => {
  mocks.access.mockReturnValue({ canManageOpenIddictTokens: true });
  render(
    <App>
      <TokenManagement />
    </App>,
  );
  fireEvent.click(screen.getByRole('button', { name: '限定范围' }));
  fireEvent.change(screen.getByLabelText('用户 ID'), {
    target: { value: 'A' },
  });
  fireEvent.click(screen.getByRole('button', { name: /查\s*询/ }));
  await waitFor(() =>
    expect(mocks.tokens).toHaveBeenLastCalledWith(
      expect.objectContaining({
        filters: [expect.objectContaining({ field: 'subject' })],
      }),
    ),
  );
  fireEvent.click(screen.getByRole('button', { name: /重\s*置/ }));
  await waitFor(() =>
    expect(mocks.tokens).toHaveBeenLastCalledWith(
      expect.objectContaining({ filters: [] }),
    ),
  );
  expect(screen.getByLabelText('用户 ID')).toHaveValue('');
});

it('应用筛选由服务端按关键词查询，撤权收起未提交的吊销表单', async () => {
  mocks.access.mockReturnValue({
    canManageOpenIddictApplications: true,
    canManageOpenIddictTokens: true,
    canRevokeTokens: true,
  });
  mocks.applications.mockImplementation(async ({ keyword }) =>
    keyword === '第101'
      ? { items: [{ id: 'late', clientId: '第101个应用' }], totalCount: 1 }
      : { items: [], totalCount: 105 },
  );
  const page = () => (
    <App>
      <TokenManagement />
    </App>
  );
  const view = render(page());
  fireEvent.click(screen.getByRole('button', { name: '限定范围' }));
  const input = screen.getByRole('combobox', { name: '应用' });
  fireEvent.mouseDown(input);
  fireEvent.change(input, { target: { value: '第101' } });
  fireEvent.click(await screen.findByText('第101个应用'));
  expect(mocks.applications).toHaveBeenLastCalledWith(
    expect.objectContaining({ keyword: '第101', skipCount: 0 }),
    expect.any(AbortSignal),
  );
  fireEvent.click(screen.getByText('按用户吊销'));
  await screen.findByRole('dialog');
  mocks.access.mockReturnValue({ canManageOpenIddictTokens: true });
  view.rerender(page());
  expect(screen.queryByRole('dialog')).toBeNull();
  expect(screen.queryByText('按用户吊销')).toBeNull();
});

it('从客户端打开时令牌和授权都精确限定应用，用户级吊销仍跨应用', async () => {
  mocks.access.mockReturnValue({
    canManageOpenIddictTokens: true,
    canManageOpenIddictApplications: true,
    canRevokeTokens: true,
  });
  history.replaceState({}, '', '?applicationId=app-a');
  try {
    render(
      <App>
        <TokenManagement />
      </App>,
    );
    const scoped = expect.objectContaining({
      filters: [
        {
          field: 'applicationId',
          join: 'and',
          conditions: [{ op: 'eq', value: 'app-a' }],
        },
      ],
    });
    await waitFor(() => expect(mocks.tokens).toHaveBeenCalledWith(scoped));
    expect(screen.getByText('按用户吊销（所有应用）')).toBeVisible();
    fireEvent.click(screen.getByRole('tab', { name: '授权' }));
    await waitFor(() =>
      expect(mocks.authorizations).toHaveBeenCalledWith(scoped),
    );
    expect(mocks.applications).not.toHaveBeenCalled();
  } finally {
    history.replaceState({}, '', '/');
  }
});

it('同页切换应用后，上一应用的令牌和已打开的吊销确认框立即退出', async () => {
  mocks.access.mockReturnValue({
    canManageOpenIddictTokens: true,
    canRevokeTokens: true,
  });
  mocks.tokens
    .mockResolvedValueOnce({
      items: [
        { id: 'token-a', applicationClientId: 'Client A', status: 'valid' },
      ],
      totalCount: 1,
    })
    .mockImplementation(() => new Promise(() => {}));
  const body = () => (
    <App>
      <TokenManagement />
    </App>
  );
  const state = history.state;
  const url = location.href;
  try {
    history.replaceState({}, '', '?applicationId=app-a');
    const view = render(body());
    fireEvent.click(await screen.findByRole('button', { name: /^吊\s*销$/ }));
    const confirm = await screen.findByRole('button', { name: '吊销此令牌' });
    expect(confirm).toBeEnabled();
    history.replaceState({}, '', '?applicationId=app-b');
    view.rerender(body());
    expect(confirm).not.toBeInTheDocument();
    await waitFor(() =>
      expect(
        mocks.tokens.mock.lastCall?.[0].filters[0].conditions[0].value,
      ).toBe('app-b'),
    );
    expect(screen.queryByText('Client A')).toBeNull();
    expect(screen.queryByRole('button', { name: /^吊\s*销$/ })).toBeNull();
  } finally {
    history.replaceState(state, '', url);
  }
});
