import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { MENU_TYPE, type MenuTreeDto } from '@/abp/menus';
import {
  getPackageMenuSelection,
  queryTenantPackages,
  updatePackageMenuSelection,
} from '@/abp/tenantPackages';
import { tenantPackageOptionsKey } from '@/pages/tenants/hooks/useTenantPackageOptions';
import { queryClient } from '@/queryClient';
import TenantPackagePage from './index';

let editable = true;
vi.mock('@umijs/max', () => ({
  useAccess: () => ({ canUpdateTenantPackages: editable }),
}));
vi.mock('@/abp/tenantPackages', () => ({
  getPackageMenuSelection: vi.fn(),
  updatePackageMenuSelection: vi.fn(),
  queryTenantPackages: vi.fn(),
}));
const shared = { orderNo: 1, isEnabled: true, isHide: false };
const tree: MenuTreeDto[] = [
  {
    ...shared,
    id: 'business',
    title: '业务',
    type: MENU_TYPE.Catalog,
    children: [
      {
        ...shared,
        id: 'orders',
        title: '订单',
        type: MENU_TYPE.Menu,
        children: [],
      },
      {
        ...shared,
        id: 'reports',
        title: '报表',
        type: MENU_TYPE.Menu,
        children: [],
      },
    ],
  },
];
const checkbox = (name: string) =>
  screen.getByRole('checkbox', { name: new RegExp(`${name}$`) });
const save = () => screen.getByRole('button', { name: /保\s*存/ });

function renderPackage() {
  render(
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <App>
        <TenantPackagePage />
      </App>
    </ConfigProvider>,
  );
  return screen.findByText(editable ? '菜单配置' : '查看菜单');
}

describe('租户套餐菜单', () => {
  beforeEach(() => {
    editable = true;
    vi.resetAllMocks();
    vi.mocked(queryTenantPackages).mockResolvedValue({
      totalCount: 1,
      items: [{ id: 'plan', name: '标准版', menuCount: 0 }],
    });
    vi.mocked(getPackageMenuSelection).mockResolvedValue({
      tree,
      checkedMenuIds: ['business', 'orders'],
    });
  });

  it('旧套餐含上级目录时仅回显已选子页，取消同级后保存与重开一致', async () => {
    queryClient.setQueryData(tenantPackageOptionsKey, [
      { value: 'plan', label: '旧菜单数' },
    ]);
    fireEvent.click(await renderPackage());
    await screen.findByRole('tree');
    await waitFor(() =>
      expect(screen.getByText(/重置租户菜单，保留角色授权/)).toBeVisible(),
    );
    expect(checkbox('业务')).toBePartiallyChecked();
    expect(checkbox('订单')).toBeChecked();
    expect(checkbox('报表')).not.toBeChecked();
    fireEvent.click(checkbox('报表'));
    expect(checkbox('业务')).toBeChecked();
    fireEvent.click(checkbox('订单'));
    expect(checkbox('业务')).toBePartiallyChecked();
    expect(checkbox('订单')).not.toBeChecked();
    expect(checkbox('报表')).toBeChecked();
    fireEvent.click(save());
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(updatePackageMenuSelection).toHaveBeenCalledTimes(1);
    expect(
      queryClient.getQueryState(tenantPackageOptionsKey)?.isInvalidated,
    ).toBe(true);
    const [id, checkedMenuIds] = vi.mocked(updatePackageMenuSelection).mock
      .calls[0];
    expect(id).toBe('plan');
    expect(checkedMenuIds).toContain('business');
    expect(checkedMenuIds.filter((key) => key !== 'business')).toEqual([
      'reports',
    ]);
    vi.mocked(getPackageMenuSelection).mockResolvedValue({
      tree,
      checkedMenuIds,
    });
    fireEvent.click(screen.getByText('菜单配置'));
    await screen.findByRole('tree');
    expect(checkbox('业务')).toBePartiallyChecked();
    expect(checkbox('订单')).not.toBeChecked();
    expect(checkbox('报表')).toBeChecked();
  });

  it('只读查看保留半选状态且不提供保存入口', async () => {
    editable = false;
    fireEvent.click(await renderPackage());
    await screen.findByRole('tree');
    expect(checkbox('业务')).toBePartiallyChecked();
    expect(checkbox('报表')).toHaveAttribute('aria-disabled', 'true');
    expect(screen.queryByRole('button', { name: /保\s*存/ })).toBeNull();
  });

  it('读取失败时禁止提交空树，重试加载原配置', async () => {
    vi.mocked(getPackageMenuSelection).mockRejectedValueOnce(
      new Error('offline'),
    );
    fireEvent.click(await renderPackage());
    await screen.findByText('加载菜单失败');
    expect(save()).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    await screen.findByRole('tree');
    expect(checkbox('订单')).toBeChecked();
    expect(updatePackageMenuSelection).not.toHaveBeenCalled();
  });
});
