import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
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
import {
  applyTenantPackage,
  getTenantPackages,
  previewTenantPackage,
} from '@/abp/tenantPackages';
import ApplyPackageModal from './ApplyPackageModal';

vi.mock('@/abp/tenantPackages', () => ({
  getTenantPackages: vi.fn(),
  applyTenantPackage: vi.fn(),
  previewTenantPackage: vi.fn(),
}));
beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(getTenantPackages).mockResolvedValue({
    items: [{ id: 'standard', name: '标准版', menuCount: 1 }],
    totalCount: 1,
  });
});

it('目录超过单页时搜索完整套餐，选择结果用于精确预览', async () => {
  vi.mocked(getTenantPackages)
    .mockResolvedValueOnce({
      items: [{ id: 'standard', name: '标准版', menuCount: 1 }],
      totalCount: 101,
    })
    .mockResolvedValueOnce({
      items: [{ id: 'late', name: '第 101 个套餐', menuCount: 3 }],
      totalCount: 1,
    });
  vi.mocked(previewTenantPackage).mockResolvedValue({
    added: [],
    removed: [],
    previewStamp: 'after-filter',
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <App>
        <ApplyPackageModal
          actorId="operator"
          record={{ id: 'tenant', name: '测试' }}
          onSuccess={vi.fn()}
        />
      </App>
    </QueryClientProvider>,
  );
  expect(getTenantPackages).not.toHaveBeenCalled();
  fireEvent.click(screen.getByText('应用套餐'));
  const input = await screen.findByRole('combobox');
  fireEvent.mouseDown(input);
  await screen.findByText(/标准版（1 个菜单）/);
  fireEvent.change(input, { target: { value: '101' } });
  await waitFor(() =>
    expect(getTenantPackages).toHaveBeenLastCalledWith(
      expect.objectContaining({ filter: '101' }),
      expect.any(AbortSignal),
    ),
  );
  const match = await screen.findByText(/第 101 个套餐/);
  expect(screen.queryByText('取消套餐并重置为全量菜单')).toBeNull();
  fireEvent.click(match);
  await waitFor(() =>
    expect(previewTenantPackage).toHaveBeenCalledWith(
      'tenant',
      'late',
      'operator',
      expect.any(AbortSignal),
    ),
  );
  expect(applyTenantPackage).not.toHaveBeenCalled();
});

it('空选择不执行重置，明确选套餐或全量菜单才提交，重开不会沿用旧选择', async () => {
  const done = vi.fn();
  vi.mocked(previewTenantPackage)
    .mockRejectedValueOnce(new Error('offline'))
    .mockResolvedValue({
      added: ['工作台'],
      removed: ['自定义页'],
      previewStamp: 'current-stamp',
    });
  render(
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <QueryClientProvider client={new QueryClient()}>
        <App>
          <ApplyPackageModal
            actorId="operator"
            record={{ id: 'tenant', name: '演示公司' }}
            onSuccess={done}
          />
        </App>
      </QueryClientProvider>
    </ConfigProvider>,
  );
  const open = async () => {
    fireEvent.click(screen.getByText('应用套餐'));
    return within(await screen.findByRole('dialog'));
  };
  const first = await open();
  await waitFor(() =>
    expect(
      first.getByText(/覆盖该租户现有的菜单配置，保留角色的功能权限/),
    ).toBeVisible(),
  );
  fireEvent.click(first.getByRole('button', { name: '重置租户菜单' }));
  expect(await first.findByText('请选择套餐或全量菜单')).toBeVisible();
  expect(applyTenantPackage).not.toHaveBeenCalled();
  fireEvent.mouseDown(first.getByRole('combobox'));
  fireEvent.click(await screen.findByText(/标准版（1 个菜单）/));
  const retry = await first.findByRole('button', { name: /重\s*试/ });
  expect(first.getByRole('button', { name: '重置租户菜单' })).toBeDisabled();
  expect(applyTenantPackage).not.toHaveBeenCalled();
  fireEvent.click(retry);
  expect(await first.findByText(/新增 1 页，移除 1 页/)).toBeVisible();
  fireEvent.click(first.getByText('查看页面变化'));
  expect(first.getByText('移除 自定义页')).toBeVisible();
  fireEvent.click(first.getByRole('button', { name: '重置租户菜单' }));
  await waitFor(() => expect(done).toHaveBeenCalledTimes(1));
  expect(applyTenantPackage).toHaveBeenCalledExactlyOnceWith(
    'tenant',
    'standard',
    'current-stamp',
    'operator',
  );
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  const second = await open();
  expect(second.queryByText(/标准版（1 个菜单）/)).toBeNull();
  fireEvent.mouseDown(second.getByRole('combobox'));
  fireEvent.click(await screen.findByText('取消套餐并重置为全量菜单'));
  expect(await second.findByText(/新增 1 页/)).toBeVisible();
  expect(previewTenantPackage).toHaveBeenLastCalledWith(
    'tenant',
    null,
    'operator',
    expect.any(AbortSignal),
  );
  fireEvent.click(second.getByRole('button', { name: '重置租户菜单' }));
  await waitFor(() => expect(done).toHaveBeenCalledTimes(2));
  expect(applyTenantPackage).toHaveBeenLastCalledWith(
    'tenant',
    null,
    'current-stamp',
    'operator',
  );
});

it.each([
  [409, '租户或菜单已变化，本次未重置。请重新预览后再确认。'],
  [503, '未能确认重置结果，请重新预览并核对菜单。'],
])(
  '重置返回 %i 时保留来源，区分冲突与未知结果，不重放旧请求',
  async (status, feedback) => {
    const done = vi.fn();
    vi.mocked(previewTenantPackage)
      .mockResolvedValueOnce({ added: [], removed: ['A'], previewStamp: 'old' })
      .mockResolvedValueOnce({
        added: ['B'],
        removed: [],
        previewStamp: 'new',
      });
    vi.mocked(applyTenantPackage)
      .mockClear()
      .mockRejectedValueOnce({ response: { status } });
    render(
      <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
        <QueryClientProvider client={new QueryClient()}>
          <App>
            <ApplyPackageModal
              actorId="operator"
              record={{ id: 'tenant', name: '测试租户' }}
              onSuccess={done}
            />
          </App>
        </QueryClientProvider>
      </ConfigProvider>,
    );
    fireEvent.click(screen.getByText('应用套餐'));
    const dialog = within(await screen.findByRole('dialog'));
    fireEvent.mouseDown(dialog.getByRole('combobox'));
    fireEvent.click(await screen.findByText(/标准版（1 个菜单）/));
    await dialog.findByText(/新增 0 页，移除 1 页/);
    const submit = dialog.getByRole('button', { name: '重置租户菜单' });
    fireEvent.click(submit);
    const again = await dialog.findByRole('button', { name: '重新预览' });
    expect(dialog.getByText(feedback)).toBeVisible();
    expect(submit).toBeDisabled();
    expect(done).not.toHaveBeenCalled();
    expect(applyTenantPackage).toHaveBeenCalledExactlyOnceWith(
      'tenant',
      'standard',
      'old',
      'operator',
    );
    fireEvent.click(again);
    expect(await dialog.findByText(/新增 1 页，移除 0 页/)).toBeVisible();
    expect(applyTenantPackage).toHaveBeenCalledTimes(1);
    fireEvent.click(submit);
    await waitFor(() => expect(done).toHaveBeenCalledTimes(1));
    expect(applyTenantPackage).toHaveBeenLastCalledWith(
      'tenant',
      'standard',
      'new',
      'operator',
    );
  },
);
