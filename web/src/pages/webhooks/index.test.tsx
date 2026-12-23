vi.mock('@/abp/gridQuery', async (actual) => ({
  ...(await actual<typeof import('@/abp/gridQuery')>()),
  postGridQuery: (url: string, input: unknown) =>
    (url.includes('subscription') ? mocks.subscriptions : mocks.records)(input),
}));

import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { App } from 'antd';
import { beforeEach, expect, it, vi } from 'vitest';
import { ListHistoryProvider } from '@/components/table/listHistory';
import WebhooksPage from './index';

const mocks = vi.hoisted(() => ({
  access: vi.fn(),
  setParams: vi.fn(),
  create: vi.fn(),
  subscriptions: vi.fn(),
  records: vi.fn(),
}));

vi.mock('@umijs/max', () => ({
  useAccess: mocks.access,
  useSearchParams: () => [
    new URLSearchParams(location.search),
    mocks.setParams,
  ],
  Link: ({ to, children }: { to: string; children: string }) => (
    <a href={to}>{children}</a>
  ),
}));
vi.mock('@/abp/webhooks', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/abp/webhooks')>()),
  createWebhookSubscription: mocks.create,
  deleteWebhookSendRecord: vi.fn(),
  deleteWebhookSubscription: vi.fn(),
  resendWebhookSendRecord: vi.fn(),
  updateWebhookSubscription: vi.fn(),
}));
beforeEach(() => {
  vi.resetAllMocks();
  mocks.subscriptions.mockResolvedValue({ items: [], totalCount: 0 });
  mocks.records.mockResolvedValue({ items: [], totalCount: 0 });
});

it('独立发送记录权限默认打开记录，并能查询最终失败', async () => {
  mocks.access.mockReturnValue({ canManageWebhookSendRecords: true });
  render(
    <App>
      <WebhooksPage />
    </App>,
  );
  await waitFor(() => expect(mocks.records).toHaveBeenCalled());
  expect(screen.queryByRole('tab', { name: '订阅' })).toBeNull();
  expect(mocks.subscriptions).not.toHaveBeenCalled();
  expect(screen.queryByRole('combobox', { name: '结果' })).toBeNull();
  fireEvent.click(screen.getByRole('button', { name: '筛选' }));
  fireEvent.mouseDown(await screen.findByRole('combobox', { name: '结果' }));
  fireEvent.click(await screen.findByText('失败'));
  fireEvent.click(screen.getByRole('button', { name: '应用筛选' }));
  await waitFor(() =>
    expect(mocks.records).toHaveBeenLastCalledWith(
      expect.objectContaining({
        filters: [
          {
            field: 'succeeded',
            join: 'and',
            conditions: [{ op: 'eq', value: 'false' }],
          },
        ],
      }),
    ),
  );
});

it('仅订阅权限不展示或读取发送记录', async () => {
  mocks.access.mockReturnValue({ canManageWebhooks: true });
  render(
    <App>
      <WebhooksPage />
    </App>,
  );
  await waitFor(() => expect(mocks.subscriptions).toHaveBeenCalled());
  expect(screen.queryByRole('tab', { name: '发送记录' })).toBeNull();
  expect(mocks.records).not.toHaveBeenCalled();
});

it('订阅联查给服务端传入精确范围，并可按原订阅返回', async () => {
  mocks.access.mockReturnValue({
    canManageWebhooks: true,
    canManageWebhookSendRecords: true,
  });
  const id = '17864754-5573-4f95-ba56-fe0d6c9ac5bb';
  mocks.records.mockResolvedValue({
    items: [{ id: '1', subscriptionId: id, eventName: 'created' }],
    totalCount: 1,
  });
  history.replaceState({}, '', `?tab=records&subscriptionId=${id}`);
  try {
    render(
      <App>
        <WebhooksPage />
      </App>,
    );
    expect(
      await screen.findByRole('link', { name: '来源订阅' }),
    ).toHaveAttribute('href', `?subscriptionId=${id}`);
    expect(mocks.records).toHaveBeenCalledWith(
      expect.objectContaining({
        filters: [
          {
            field: 'subscriptionId',
            join: 'and',
            conditions: [{ op: 'eq', value: id }],
          },
        ],
      }),
    );
    fireEvent.click(screen.getByRole('tab', { name: '订阅' }));
    expect(mocks.setParams).toHaveBeenCalledWith({
      tab: 'subscriptions',
      subscriptionId: id,
    });
    expect(mocks.subscriptions).not.toHaveBeenCalled();
  } finally {
    history.replaceState({}, '', '/');
  }
});

it('从发送记录返回时恢复来源订阅的排序', async () => {
  mocks.access.mockReturnValue({
    canManageWebhooks: true,
    canManageWebhookSendRecords: true,
  });
  const body = () => (
    <ListHistoryProvider>
      <App>
        <WebhooksPage />
      </App>
    </ListHistoryProvider>
  );
  const state = history.state;
  const url = location.href;
  history.replaceState({ key: 'source' }, '', '/?tab=subscriptions');
  try {
    const view = render(body());
    await waitFor(() => expect(mocks.subscriptions).toHaveBeenCalled());
    fireEvent.click(await screen.findByRole('columnheader', { name: /地址/ }));
    const sort = [{ field: 'webhookUri', direction: 'asc' }];
    await waitFor(() =>
      expect(mocks.subscriptions.mock.lastCall?.[0].sort).toEqual(sort),
    );
    history.replaceState({ key: 'records' }, '', '/?tab=records');
    view.rerender(body());
    await waitFor(() => expect(mocks.records).toHaveBeenCalled());
    mocks.subscriptions.mockClear();
    history.replaceState({ key: 'source' }, '', '/?tab=subscriptions');
    view.rerender(body());
    await waitFor(() => expect(mocks.subscriptions).toHaveBeenCalled());
    expect(mocks.subscriptions.mock.lastCall?.[0].sort).toEqual(sort);
  } finally {
    history.replaceState(state, '', url);
  }
});

it('保存订阅期间连点只提交一次', async () => {
  mocks.access.mockReturnValue({
    canManageWebhooks: true,
    canCreateWebhookSubscriptions: true,
  });
  let finish!: () => void;
  mocks.create.mockReturnValue(
    new Promise<void>((resolve) => {
      finish = resolve;
    }),
  );
  render(
    <App>
      <WebhooksPage />
    </App>,
  );
  fireEvent.click(await screen.findByRole('button', { name: '新建订阅' }));
  fireEvent.change(
    await screen.findByPlaceholderText('https://receiver.example.com/hook'),
    { target: { value: 'https://hooks.example.test/test' } },
  );
  fireEvent.change(screen.getByPlaceholderText('至少 16 位随机字符串'), {
    target: { value: 'test-only-dummy-key' },
  });
  fireEvent.change(
    screen.getByPlaceholderText('identity.user.created, identity.user.updated'),
    { target: { value: 'identity.user.created' } },
  );
  const save = screen.getByRole('button', { name: /确\s*定|OK/ });
  fireEvent.click(save);
  fireEvent.click(save);
  expect(mocks.create).toHaveBeenCalledTimes(1);
  finish();
  expect(await screen.findByText('订阅已创建')).toBeInTheDocument();
});
