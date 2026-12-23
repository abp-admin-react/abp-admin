import { postGridQuery } from '@/abp/gridQuery';

vi.mock('@/abp/gridQuery', () => ({ postGridQuery: vi.fn() }));

import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { App as AntdApp } from 'antd';
import type React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as service from '@/abp/notificationManagement';
import NotificationDetailDrawer from './components/NotificationDetail';

vi.mock('@umijs/max', () => ({
  useModel: () => ({ initialState: { currentUser: { userid: 'operator' } } }),
  useAccess: () => ({ canManageNotifications: true }),
  useLocation: () => ({ pathname: '/system/notifications', search: '' }),
}));

vi.mock('@/abp/notificationManagement', async () => {
  const actual = await vi.importActual<
    typeof import('@/abp/notificationManagement')
  >('@/abp/notificationManagement');
  return {
    ...actual,
    getNotificationDetail: vi.fn(),
    retryNotification: vi.fn(),
    broadcastNotification: vi.fn(),
    sendNotificationToUsers: vi.fn(),
    getBroadcast: vi.fn(),
  };
});

vi.mock('@/hooks/useDictionary', () => ({
  useDictionary: () => ({
    items: [],
    loading: false,
    valueEnum: {},
    options: [
      { label: '邮件', value: 'Mailing' },
      { label: '短信', value: 'Sms' },
      { label: '站内信', value: 'InApp' },
    ],
  }),
}));

vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: any) => (
    <div data-testid="page-container">{children}</div>
  ),
  ModalForm: ({ children, title }: any) => (
    <div data-testid="modal-form" data-title={title}>
      {children}
    </div>
  ),
  ProFormText: ({ label }: any) => <input aria-label={label} />,
  ProFormTextArea: ({ label }: any) => <textarea aria-label={label} />,
  ProFormSelect: ({ label }: any) => <select aria-label={label} />,
  ProFormRadio: {
    Group: ({ label }: any) => <fieldset aria-label={label} />,
  },
  ProFormCheckbox: {
    Group: ({ label }: any) => <fieldset aria-label={label} />,
  },
  ProFormDependency: ({ children }: any) => children({}),
}));

function renderWithClient(node: React.ReactElement) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <AntdApp>{node}</AntdApp>
    </QueryClientProvider>,
  );
}

const mockList = {
  items: [
    {
      id: 'n1',
      userId: 'u1',
      userName: 'admin',
      notificationInfoId: 'i1',
      notificationMethod: 'InApp',
      success: true,
      creationTime: '2026-08-20T10:00:00Z',
      retryCount: 0,
      retryForNotificationId: null,
      finalSuccess: true,
    },
  ],
  totalCount: 1,
};

describe('NotificationsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(postGridQuery).mockResolvedValue(mockList as never);
  });

  it('挂载即请求发送记录列表', async () => {
    const { default: Page } = await import('./index');
    renderWithClient(<Page />);

    await waitFor(() => {
      expect(postGridQuery).toHaveBeenCalledWith(
        expect.stringContaining('/query'),
        expect.objectContaining({ skipCount: 0, maxResultCount: 20 }),
        expect.any(AbortSignal),
      );
    });
  });

  it('渲染规格要求的列（且没有"按内容搜索"输入框）', async () => {
    const { default: Page } = await import('./index');
    renderWithClient(<Page />);

    const columns = await screen.findAllByRole('columnheader');
    const titles = columns.map((c) => c.textContent?.trim());
    expect(titles).toContain('创建时间');
    expect(titles).toContain('渠道');
    expect(titles).toContain('接收人');
    expect(titles).toContain('状态');
    expect(titles).toContain('重试次数');
    expect(titles).toContain('操作');
    expect(titles).not.toContain('内容');
    expect(titles).not.toContain('正文');
  });

  it('包含重试明细时只在失败的原始记录上提供重试，一次确认仅请求该原记录', async () => {
    const failed = {
      ...mockList.items[0],
      success: false,
      finalSuccess: false,
    };
    vi.mocked(postGridQuery).mockResolvedValue({
      items: [
        { ...failed, retryCount: 1 },
        { ...failed, id: 'failed-attempt', retryForNotificationId: 'n1' },
        { ...failed, id: 'pending', finalSuccess: null },
        { ...failed, id: 'done', finalSuccess: true },
      ],
      totalCount: 4,
    });
    const { default: Page } = await import('./index');
    renderWithClient(<Page />);
    const buttons = await screen.findAllByRole('button', { name: /^重\s*试$/ });
    expect(buttons).toHaveLength(1);
    fireEvent.click(buttons[0]);
    expect(service.retryNotification).not.toHaveBeenCalled();
    fireEvent.click(await screen.findByRole('button', { name: '确认重试' }));
    await waitFor(() =>
      expect(service.retryNotification).toHaveBeenCalledExactlyOnceWith('n1', {
        expectedUserId: 'operator',
        expectedTenantId: null,
      }),
    );
  });

  it('工具栏有发送入口', async () => {
    const { default: Page } = await import('./index');
    renderWithClient(<Page />);

    expect(await screen.findByText('发送通知 / 公告')).toBeInTheDocument();
  });

  it('详情抽屉渲染尝试链（Timeline content 契约回归）', async () => {
    vi.mocked(service.getNotificationDetail).mockResolvedValue({
      ...mockList.items[0],
      retryForNotificationId: null,
      notificationInfoProperties: { title: 'hi' },
      attempts: [
        {
          id: 'a1',
          success: true,
          creationTime: '2026-08-20T10:00:01Z',
          failureReason: null,
        },
        {
          id: 'a2',
          success: false,
          creationTime: '2026-08-20T10:01:01Z',
          failureReason: 'SMTP 连接超时',
        },
      ],
    } as never);

    renderWithClient(
      <NotificationDetailDrawer id="n1" open onClose={() => {}} />,
    );

    expect(await screen.findByText(/第 1 次/)).toBeInTheDocument();
    expect(screen.getByText(/第 2 次/)).toBeInTheDocument();
    expect(screen.getByText('SMTP 连接超时')).toBeInTheDocument();
  });
});
