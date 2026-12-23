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
import { createTenant } from '@/abp/tenants';
import CreateTenantModal from './CreateTenantModal';

vi.mock('@/abp/tenants', () => ({ createTenant: vi.fn() }));
vi.mock('@/requestErrorConfig', () => ({
  isNotFound: (e: { status: number }) => e.status === 404,
}));
vi.mock('../hooks/useTenantPackageOptions', () => ({
  useTenantPackageOptions: () => ({
    options: [{ value: 'team', label: '协作套餐' }],
    loading: false,
    refetch: vi.fn(),
  }),
}));

const fields = {
  name: 'shop',
  adminEmailAddress: 'shop@example.test',
  adminPassword: 'Demo!Password42',
};
const done = vi.fn();
beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(createTenant).mockResolvedValue({
    id: 'shop-id',
    name: fields.name,
  });
});

async function open(options: boolean) {
  render(
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <App>
        <CreateTenantModal
          canApplyPackage={options}
          editions={
            options ? [{ id: 'standard', displayName: '标准版' }] : undefined
          }
          onSuccess={done}
        />
      </App>
    </ConfigProvider>,
  );
  fireEvent.click(screen.getByRole('button', { name: '新建租户' }));
  const dialog = within(await screen.findByRole('dialog'));
  for (const [label, value] of [
    ['租户名称', fields.name],
    ['管理员邮箱', fields.adminEmailAddress],
    ['管理员密码', fields.adminPassword],
  ]) {
    fireEvent.change(dialog.getByLabelText(label), { target: { value } });
  }
  return dialog;
}

it('没有版本和套餐权限时只提交基本资料', async () => {
  const dialog = await open(false);
  expect(dialog.queryByRole('combobox')).toBeNull();
  fireEvent.click(dialog.getByRole('button', { name: /确\s*定/ }));
  await waitFor(() => expect(done).toHaveBeenCalledTimes(1));
  expect(createTenant).toHaveBeenCalledExactlyOnceWith(
    fields,
    expect.any(Function),
  );
});

it('一次提交版本和套餐，失败后保留选择，重试成功后才关闭', async () => {
  const dialog = await open(true);
  for (const [name, label] of [
    [/功能版本/, '标准版'],
    [/菜单套餐/, '协作套餐'],
  ] as const) {
    fireEvent.mouseDown(dialog.getByRole('combobox', { name }));
    fireEvent.click(
      await screen.findByText(label, {
        selector: '.ant-select-item-option-content',
      }),
    );
  }
  vi.mocked(createTenant).mockRejectedValueOnce({ status: 404 });
  const submit = dialog.getByRole('button', { name: /确\s*定/ });
  fireEvent.click(submit);
  expect(await dialog.findByText('版本或套餐已变更，请重新选择')).toBeVisible();
  const input = { ...fields, editionId: 'standard', packageId: 'team' };
  expect(createTenant).toHaveBeenCalledExactlyOnceWith(
    input,
    expect.any(Function),
  );
  expect(done).not.toHaveBeenCalled();
  expect(dialog.getByLabelText('租户名称')).toHaveValue(fields.name);
  fireEvent.click(submit);
  await waitFor(() => expect(done).toHaveBeenCalledTimes(1));
  expect(createTenant).toHaveBeenNthCalledWith(2, input, expect.any(Function));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

it('套餐在填写时被清空，错误只出现在套餐字段，其他信息不丢失', async () => {
  const dialog = await open(true);
  fireEvent.mouseDown(dialog.getByRole('combobox', { name: /菜单套餐/ }));
  fireEvent.click(
    await screen.findByText('协作套餐', {
      selector: '.ant-select-item-option-content',
    }),
  );
  const message = '所选套餐没有菜单，请改选有菜单的套餐。';
  const handled = vi.fn();
  vi.mocked(createTenant).mockImplementationOnce(async (_, showErrors) => {
    handled(showErrors?.([{ members: ['packageId'], message }]));
    throw { status: 400 };
  });
  fireEvent.click(dialog.getByRole('button', { name: /确\s*定/ }));
  expect(await dialog.findByText(message)).toBeVisible();
  expect(handled).toHaveBeenCalledExactlyOnceWith(true);
  expect(dialog.queryByText(/开通未确认/)).toBeNull();
  expect(done).not.toHaveBeenCalled();
  expect(dialog.getByLabelText('租户名称')).toHaveValue(fields.name);
});
