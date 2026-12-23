import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import dayjs from 'dayjs';
import { beforeEach, expect, it, vi } from 'vitest';
import { updateTenantSubscription } from '@/abp/tenants';
import TenantEditionForm from './TenantEditionForm';

vi.mock('@/abp/tenants', () => ({ updateTenantSubscription: vi.fn() }));
beforeEach(() => vi.clearAllMocks());

async function show(canChangeExpiry: boolean, canChangeEdition: boolean) {
  const done = vi.fn();
  render(
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <App>
        <TenantEditionForm
          record={{
            id: 'tenant-a',
            name: '商户',
            concurrencyStamp: 'version-1',
            extraProperties: {
              EditionId: 'basic',
              EditionEndDateUtc: '2031-03-02T00:00:00',
            },
          }}
          editions={
            canChangeEdition
              ? [
                  { id: 'basic', displayName: '基础版' },
                  { id: 'advanced', displayName: '专业版' },
                ]
              : undefined
          }
          canChangeExpiry={canChangeExpiry}
          onSuccess={done}
        />
      </App>
    </ConfigProvider>,
  );
  fireEvent.click(screen.getByText('版本与续期'));
  const form = within(await screen.findByRole('dialog'));
  return { form, done };
}

it('有换版权限时只更换功能版本，不代改受限的期限', async () => {
  const { form, done } = await show(false, true);
  expect(form.queryByLabelText('版本到期时间')).toBeNull();
  fireEvent.mouseDown(form.getByRole('combobox'));
  fireEvent.click(await screen.findByText('专业版'));
  fireEvent.click(form.getByText('保存变更'));
  await waitFor(() => expect(done).toHaveBeenCalledOnce());
  expect(updateTenantSubscription).toHaveBeenCalledExactlyOnceWith('tenant-a', {
    concurrencyStamp: 'version-1',
    changeEdition: true,
    editionId: 'advanced',
    changeExpiry: false,
  });
});

it('仅续期时允许明确清空日期，保留不可修改的功能版本', async () => {
  const { form, done } = await show(true, false);
  expect(form.queryByRole('combobox')).toBeNull();
  const input = form.getByLabelText('版本到期时间');
  expect(input).toHaveValue(
    dayjs('2031-03-02T00:00:00Z').format('YYYY-MM-DD HH:mm:ss'),
  );
  const clear = input
    .closest('.ant-picker')
    ?.querySelector('.ant-picker-clear');
  expect(clear).toBeTruthy();
  fireEvent.mouseDown(clear as HTMLElement);
  fireEvent.click(clear as HTMLElement);
  fireEvent.click(form.getByText('保存变更'));
  await waitFor(() => expect(done).toHaveBeenCalledOnce());
  expect(updateTenantSubscription).toHaveBeenCalledExactlyOnceWith('tenant-a', {
    concurrencyStamp: 'version-1',
    changeEdition: false,
    changeExpiry: true,
    editionEndDateUtc: null,
  });
});

it('没有修改时保留原有日期，不产生无意义更新', async () => {
  const { form, done } = await show(true, true);
  fireEvent.click(form.getByText('保存变更'));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(done).not.toHaveBeenCalled();
  expect(updateTenantSubscription).not.toHaveBeenCalled();
});
