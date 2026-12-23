import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { beforeEach, expect, it, vi } from 'vitest';
import SendNotificationForm from './SendNotificationForm';

const api = vi.hoisted(() => ({
  preview: vi.fn(),
  broadcast: vi.fn(),
  send: vi.fn(),
  roles: vi.fn(),
  progress: vi.fn(),
}));
vi.mock('@umijs/max', () => ({ useAccess: () => ({ canManageRoles: true }) }));
vi.mock('@/hooks/useDictionary', () => ({
  useDictionary: () => ({ options: [{ label: '站内信', value: 'InApp' }] }),
}));
vi.mock('@/abp/identity', () => ({ getRoles: api.roles }));
vi.mock('@/abp/notificationManagement', () => ({
  previewAudience: api.preview,
  broadcastNotification: api.broadcast,
  sendNotificationToUsers: api.send,
  getBroadcast: api.progress,
}));

const session = { expectedUserId: 'operator', expectedTenantId: 'tenant-1' };

function renderForm() {
  const client = new QueryClient();
  const body = (open: boolean) => (
    <QueryClientProvider client={client}>
      <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
        <App>
          <SendNotificationForm
            session={session}
            open={open}
            onOpenChange={vi.fn()}
            onSent={vi.fn()}
          />
        </App>
      </ConfigProvider>
    </QueryClientProvider>
  );
  const view = render(body(true));
  return (open: boolean) => view.rerender(body(open));
}
function fillMessage() {
  fireEvent.click(screen.getByRole('checkbox', { name: '站内信' }));
  fireEvent.change(screen.getByLabelText('标题'), {
    target: { value: '公告标题' },
  });
  fireEvent.change(screen.getByLabelText('正文'), {
    target: { value: '说明' },
  });
}
beforeEach(() => {
  vi.clearAllMocks();
  api.progress.mockResolvedValue({
    state: 'Completed',
    totalCount: 1,
    sentCount: 1,
  });
  api.roles.mockResolvedValue({ items: [{ name: '财务', id: 'role-1' }] });
  api.preview.mockResolvedValue({
    tenantName: 'shop',
    tenantId: 'tenant-1',
    count: 2,
  });
});
it('全量发送必须显式选择，核对租户和人数后取消保留草稿', async () => {
  renderForm();
  const all = await screen.findByRole('radio', { name: '全部后台账号' });
  expect(all).not.toBeChecked();
  expect(screen.queryByLabelText('标题')).toBeNull();
  fireEvent.click(all);
  fillMessage();
  fireEvent.click(screen.getByRole('button', { name: '核对接收范围' }));
  const cancel = await screen.findByRole('button', { name: '返回修改' });
  const confirm = cancel.closest<HTMLElement>('[role="dialog"]');
  if (!confirm) throw new Error('缺少接收范围确认弹窗');
  await waitFor(() =>
    expect(
      within(confirm).getByText(/约 2 个后台账号/, { selector: 'span' }),
    ).toBeVisible(),
  );
  expect(api.preview).toHaveBeenCalledWith(
    expect.objectContaining({ targetType: 'All' }),
    session,
    expect.any(AbortSignal),
  );
  expect(
    within(confirm).getByText(/租户 shop.*未开通或已撤销准入/),
  ).toBeVisible();
  expect(within(confirm).getByText(/渠道.*站内信/)).toBeVisible();
  fireEvent.click(within(confirm).getByRole('button', { name: '返回修改' }));
  await waitFor(() => expect(screen.queryByText('确认全量发送')).toBeNull());
  expect(screen.getByLabelText('标题')).toHaveValue('公告标题');
  expect(api.broadcast).not.toHaveBeenCalled();
  expect(api.send).not.toHaveBeenCalled();
});
it('收起表单再重新打开后，旧的接收范围返回不能再弹出发送确认', async () => {
  let resolve!: () => void;
  api.preview.mockReturnValueOnce(
    new Promise((done) => {
      resolve = () => done({ tenantId: 'tenant-1', count: 20 });
    }),
  );
  const show = renderForm();
  fireEvent.click(await screen.findByRole('radio', { name: '全部后台账号' }));
  fillMessage();
  fireEvent.click(screen.getByRole('button', { name: '核对接收范围' }));
  await waitFor(() => expect(api.preview).toHaveBeenCalled());
  show(false);
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  show(true);
  await screen.findByRole('radio', { name: '全部后台账号' });
  await act(async () => {
    resolve();
  });
  expect(screen.queryByText('确认全量发送')).toBeNull();
  expect(api.broadcast).not.toHaveBeenCalled();
});

it('服务端确认的租户和当前页面不一致时停止群发', async () => {
  api.preview.mockResolvedValueOnce({ tenantId: 'other', count: 5 });
  renderForm();
  fireEvent.click(await screen.findByRole('radio', { name: '全部后台账号' }));
  fillMessage();
  fireEvent.click(screen.getByRole('button', { name: '核对接收范围' }));
  await waitFor(() =>
    expect(
      screen.getByText('接收范围所属租户已变化，请重新打开页面'),
    ).toBeVisible(),
  );
  expect(screen.queryByText('确认全量发送')).toBeNull();
  expect(api.broadcast).not.toHaveBeenCalled();
  expect(api.send).not.toHaveBeenCalled();
});

it('接收范围预览不存在时保留草稿并说明不会提交', async () => {
  api.preview.mockRejectedValueOnce({ response: { status: 404 } });
  renderForm();
  fireEvent.click(await screen.findByRole('radio', { name: '全部后台账号' }));
  fillMessage();
  fireEvent.click(screen.getByRole('button', { name: '核对接收范围' }));
  await waitFor(() =>
    expect(screen.getByText('接收范围暂时无法核实，请稍后重试')).toBeVisible(),
  );
  expect(screen.getByLabelText('标题')).toHaveValue('公告标题');
  expect(screen.queryByText('确认全量发送')).toBeNull();
  expect(api.broadcast).not.toHaveBeenCalled();
});

it('已显示的发送确认随所属窗口一起关闭', async () => {
  const show = renderForm();
  fireEvent.click(await screen.findByRole('radio', { name: '全部后台账号' }));
  fillMessage();
  fireEvent.click(screen.getByRole('button', { name: '核对接收范围' }));
  await screen.findByText('确认全量发送');
  show(false);
  await waitFor(() => expect(screen.queryByText('确认全量发送')).toBeNull());
  expect(api.broadcast).not.toHaveBeenCalled();
});

it('角色只按直授人数核对，人数为零时不创建批次，确认后按所选角色提交', async () => {
  api.preview.mockResolvedValueOnce({
    count: 0,
    tenantName: null,
    tenantId: 'tenant-1',
  });
  api.broadcast.mockResolvedValue('batch-1');
  renderForm();
  fireEvent.click(await screen.findByRole('radio', { name: '角色直授成员' }));
  fireEvent.mouseDown(screen.getByRole('combobox', { name: '目标角色' }));
  fireEvent.click(await screen.findByText('财务'));
  fillMessage();
  const preview = screen.getByRole('button', { name: '核对接收范围' });
  fireEvent.click(preview);
  await waitFor(() =>
    expect(screen.getByText(/没有符合条件的后台账号/)).toBeVisible(),
  );
  expect(screen.queryByRole('button', { name: '确认发送' })).toBeNull();
  expect(api.broadcast).not.toHaveBeenCalled();
  await waitFor(() => expect(preview).toBeEnabled());
  fireEvent.click(preview);
  const cancel = await screen.findByRole('button', { name: '返回修改' });
  const confirm = cancel.closest<HTMLElement>('[role="dialog"]');
  if (!confirm) throw new Error('缺少接收范围确认弹窗');
  await waitFor(() =>
    expect(
      within(confirm).getByText(/约 2 个后台账号/, { selector: 'span' }),
    ).toBeVisible(),
  );
  expect(
    within(confirm).getByText(/直接持有「财务」.*不含仅从部门继承/),
  ).toBeVisible();
  expect(api.preview).toHaveBeenCalledWith(
    expect.objectContaining({ targetType: 'Role', targetId: 'role-1' }),
    session,
    expect.any(AbortSignal),
  );
  fireEvent.click(within(confirm).getByRole('button', { name: '确认发送' }));
  await waitFor(() =>
    expect(api.broadcast).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({
        targetType: 'Role',
        targetId: 'role-1',
        notificationMethods: ['InApp'],
      }),
      session,
    ),
  );
  expect(api.send).not.toHaveBeenCalled();
});

it('查询进度失败只重试查询，取消的批次显示终态，不重新创建广播', async () => {
  api.broadcast.mockResolvedValue('stopped');
  api.progress
    .mockRejectedValueOnce(new Error('offline'))
    .mockResolvedValueOnce({
      id: 'stopped',
      state: 'Cancelled',
      totalCount: 2,
      sentCount: 1,
    });
  renderForm();
  fireEvent.click(await screen.findByRole('radio', { name: '全部后台账号' }));
  fillMessage();
  fireEvent.click(screen.getByRole('button', { name: '核对接收范围' }));
  fireEvent.click(await screen.findByRole('button', { name: '确认全量发送' }));
  await waitFor(() =>
    expect(screen.getByText(/暂时无法获取发送进度/)).toBeVisible(),
  );
  expect(api.progress).toHaveBeenCalledExactlyOnceWith('stopped', session);
  fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
  await waitFor(() => expect(screen.getByText(/已取消/)).toBeVisible());
  expect(api.progress).toHaveBeenCalledTimes(2);
  expect(api.progress).toHaveBeenLastCalledWith('stopped', session);
  expect(api.broadcast).toHaveBeenCalledTimes(1);
  expect(api.send).not.toHaveBeenCalled();
});
