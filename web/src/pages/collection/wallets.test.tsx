import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import CollectionWalletsPage from './wallets';

const api = vi.hoisted(() => ({
  getWalletNetworks: vi.fn(),
  getWalletStatus: vi.fn(),
  setVaultAddress: vi.fn(),
  generateMnemonic: vi.fn(),
  importLegacyWallet: vi.fn(),
  setWithdrawVault: vi.fn(),
  useAccess: vi.fn(),
}));
vi.mock('@umijs/max', () => ({ useAccess: api.useAccess }));
vi.mock('@/abp/chainAdmin', () => api);
vi.mock('@/abp/withdrawal', () => ({ setWithdrawVault: api.setWithdrawVault }));

describe('收款钱包', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    api.useAccess.mockReturnValue({
      canAdminNetwork: true,
      canAdminWithdrawals: true,
      canManageCollectionWallets: true,
    });
    api.getWalletNetworks.mockResolvedValue([
      { id: 'selected-network', name: 'BSC' },
    ]);
    api.getWalletStatus.mockResolvedValue({
      networkId: 'selected-network',
      networkName: 'BSC',
      hasMnemonic: true,
      hasWithdrawKey: false,
      isWithdrawalNetwork: true,
      withdrawalNetworkName: 'BSC',
      fuelAddress: '0xfuel',
      withdrawAddress: null,
      tokens: [
        {
          symbol: 'USDT',
          vaultAddress: '0xvault',
          vaultBalance: null,
          withdrawBalance: null,
        },
      ],
    });
    api.setWithdrawVault.mockResolvedValue(undefined);
    api.setVaultAddress.mockResolvedValue(undefined);
  });

  it('钱包总览与配置按网络加载，提现私钥通过带网络 ID 的接口提交', async () => {
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('归集加油钱包');
    expect(api.getWalletStatus).toHaveBeenCalledWith('selected-network', false);
    const titles = screen.getAllByText('提现打款钱包');
    fireEvent.click(titles[titles.length - 1]);
    fireEvent.change(await screen.findByLabelText('打款地址'), {
      target: { value: `0x${'1'.repeat(40)}` },
    });
    fireEvent.change(screen.getByLabelText('私钥'), {
      target: { value: 'private-key' },
    });
    fireEvent.click(screen.getByRole('button', { name: '保存提现钱包' }));
    await waitFor(() =>
      expect(api.setWithdrawVault).toHaveBeenCalledWith(
        `0x${'1'.repeat(40)}`,
        'private-key',
        'selected-network',
      ),
    );
    await waitFor(() => expect(screen.getByLabelText('私钥')).toHaveValue(''));
  });

  it('保存失败时允许重试，保存成功即清空私钥，即使后续刷新失败', async () => {
    render(<CollectionWalletsPage />, { wrapper: App });
    await screen.findByText('归集加油钱包');
    const titles = screen.getAllByText('提现打款钱包');
    fireEvent.click(titles[titles.length - 1]);
    fireEvent.change(await screen.findByLabelText('打款地址'), {
      target: { value: `0x${'2'.repeat(40)}` },
    });
    const field = screen.getByLabelText('私钥');
    fireEvent.change(field, { target: { value: 'test-only-draft' } });
    const save = screen.getByRole('button', { name: '保存提现钱包' });
    api.setWithdrawVault.mockRejectedValueOnce(new Error('offline'));
    fireEvent.click(save);
    await waitFor(() => expect(api.setWithdrawVault).toHaveBeenCalledTimes(1));
    expect(field).toHaveValue('test-only-draft');
    api.getWalletStatus.mockRejectedValueOnce(new Error('offline'));
    fireEvent.click(save);
    await screen.findByText('刷新钱包配置失败');
    expect(api.setWithdrawVault).toHaveBeenCalledTimes(2);
    expect(field).toHaveValue('');
  });

  it('仅提现权限时保留提现配置，隐藏网络密钥和平台地址编辑', async () => {
    api.useAccess.mockReturnValue({
      canAdminNetwork: false,
      canAdminWithdrawals: true,
      canManageCollectionWallets: true,
    });
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('归集加油钱包');
    expect(screen.queryByText('充值总密钥')).toBeNull();
    expect(screen.queryByText('平台收款地址')).toBeNull();
    const titles = screen.getAllByText('提现打款钱包');
    fireEvent.click(titles[titles.length - 1]);
    expect(await screen.findByLabelText('私钥')).toBeTruthy();
  });

  it('保存平台地址后保留尚未提交的提现私钥', async () => {
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('归集加油钱包');
    const withdrawTitles = screen.getAllByText('提现打款钱包');
    fireEvent.click(withdrawTitles[withdrawTitles.length - 1]);
    fireEvent.change(await screen.findByLabelText('私钥'), {
      target: { value: 'pending-private-key' },
    });
    fireEvent.click(screen.getByText('平台收款地址', { exact: true }));
    fireEvent.change(await screen.findByLabelText('收款地址'), {
      target: { value: `0x${'2'.repeat(40)}` },
    });
    fireEvent.click(screen.getByRole('button', { name: '保存收款地址' }));
    await waitFor(() => expect(api.getWalletStatus).toHaveBeenCalledTimes(2));
    expect(screen.getByLabelText('私钥')).toHaveValue('pending-private-key');
    expect(api.setWithdrawVault).not.toHaveBeenCalled();
  });

  it('非提现运行网络不显示无效的钱包保存入口', async () => {
    const current = await api.getWalletStatus();
    api.getWalletStatus.mockResolvedValue({
      ...current,
      isWithdrawalNetwork: false,
      withdrawalNetworkName: 'BSC',
    });
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('当前提现使用 BSC 网络');
    expect(screen.queryByRole('button', { name: '保存提现钱包' })).toBeNull();
  });

  it('默认只显示钱包配置，余额按需加载', async () => {
    const current = await api.getWalletStatus();
    api.getWalletStatus.mockClear();
    api.getWalletStatus.mockImplementation(
      async (_networkId, includeBalances) =>
        includeBalances
          ? { ...current, balancesAvailable: true, fuelBnb: '12' }
          : current,
    );
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('归集加油钱包');

    expect(api.getWalletStatus.mock.calls).toEqual([
      ['selected-network', false],
    ]);
    expect(screen.queryByText(/^BNB /)).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: '查询钱包余额' }));
    expect(await screen.findByText('BNB 12')).toBeTruthy();
    expect(api.getWalletStatus).toHaveBeenCalledWith('selected-network', true);
  });

  it('没有钱包管理权限时不查询链网络或钱包地址', () => {
    api.useAccess.mockReturnValue({
      canAdminNetwork: true,
      canManageCollectionWallets: false,
    });
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    expect(screen.getByText('暂无链上钱包管理权限')).toBeTruthy();
    expect(api.getWalletNetworks).not.toHaveBeenCalled();
    expect(api.getWalletStatus).not.toHaveBeenCalled();
  });

  it('切换栏目时关闭钱包助记词弹窗', async () => {
    api.generateMnemonic.mockResolvedValue('test-only phrase');
    const page = ({ active }: { active: boolean }) => (
      <App>{active && <CollectionWalletsPage />}</App>
    );
    const view = render(page({ active: true }));
    fireEvent.click(await screen.findByText('充值总密钥', { exact: true }));
    fireEvent.click(screen.getByRole('button', { name: '生成充值总密钥' }));
    fireEvent.click(await screen.findByRole('button', { name: /^生\s*成$/ }));
    expect(
      await screen.findAllByDisplayValue('test-only phrase'),
    ).not.toHaveLength(0);

    view.rerender(page({ active: false }));
    await waitFor(() =>
      expect(screen.queryAllByDisplayValue('test-only phrase')).toHaveLength(0),
    );
  });

  it('用原助记词迁入地址清单，保留历史索引并刷新配置', async () => {
    api.getWalletStatus.mockResolvedValueOnce({
      ...(await api.getWalletStatus()),
      hasMnemonic: false,
    });
    api.getWalletStatus.mockClear();
    api.importLegacyWallet.mockResolvedValue({
      importedAddressCount: 1,
      retiredAddressCount: 1,
      addressIndexHighWaterMark: 9,
      nextAddressIndex: 10,
    });
    const manifest = {
      addressIndexHighWaterMark: 9,
      addresses: [
        {
          userId: '3edcd405-c898-4724-ac28-763d8b1d399e',
          address: `0x${'1'.repeat(40)}`,
          addressIndex: 7,
          isActive: true,
        },
        {
          userId: null,
          address: `0x${'2'.repeat(40)}`,
          addressIndex: 9,
          isActive: false,
        },
      ],
    };
    const file = new File([], 'legacy-wallet.json', {
      type: 'application/json',
    });
    file.text = async () =>
      JSON.stringify({ ...manifest, mnemonic: 'ignored file field' });
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    fireEvent.click(await screen.findByText('充值总密钥', { exact: true }));
    fireEvent.click(screen.getByRole('button', { name: '迁移旧充值钱包' }));
    const fileInput = await screen.findByLabelText('旧地址清单');
    const wordsInput = screen.getByLabelText('原充值助记词');
    expect(wordsInput).toHaveAttribute('type', 'password');
    fireEvent.change(wordsInput, { target: { value: 'test-only words' } });
    fireEvent.change(fileInput, {
      target: {
        files: [
          Object.assign(new File([], 'invalid.json'), {
            text: async () => '{}',
          }),
        ],
      },
    });
    fireEvent.click(screen.getByRole('button', { name: '校验并迁移' }));
    await screen.findByText('请按说明检查地址清单的 JSON 格式。');
    await waitFor(() => expect(fileInput).toHaveFocus());
    expect(api.importLegacyWallet).not.toHaveBeenCalled();
    fireEvent.change(fileInput, { target: { files: [file] } });
    fireEvent.click(screen.getByRole('button', { name: '校验并迁移' }));
    await waitFor(() =>
      expect(api.importLegacyWallet).toHaveBeenCalledWith('selected-network', {
        ...manifest,
        mnemonic: 'test-only words',
      }),
    );
    expect(await screen.findByText(/下一个派生索引为 10/)).toBeTruthy();
    expect(screen.queryByDisplayValue('test-only words')).toBeNull();
    expect(api.getWalletStatus.mock.calls).toEqual([
      ['selected-network', false],
      ['selected-network', false],
    ]);
  });

  it('迟到的余额响应不会覆盖刚保存的钱包配置', async () => {
    const original = await api.getWalletStatus();
    let resolveBalance!: (value: typeof original) => void;
    const pendingBalance = new Promise((resolve) => {
      resolveBalance = resolve;
    });
    const updatedAddress = `0x${'2'.repeat(40)}`;
    api.getWalletStatus.mockImplementation((_id, includeBalances) =>
      includeBalances ? pendingBalance : Promise.resolve(original),
    );
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('归集加油钱包');
    fireEvent.click(screen.getByRole('button', { name: '查询钱包余额' }));
    fireEvent.click(screen.getByText('平台收款地址', { exact: true }));
    fireEvent.change(await screen.findByLabelText('收款地址'), {
      target: { value: updatedAddress },
    });
    api.getWalletStatus.mockImplementation((_id, includeBalances) =>
      includeBalances
        ? pendingBalance
        : Promise.resolve({
            ...original,
            tokens: [{ ...original.tokens[0], vaultAddress: updatedAddress }],
          }),
    );
    fireEvent.click(screen.getByRole('button', { name: '保存收款地址' }));
    await waitFor(() =>
      expect(screen.getByLabelText('收款地址')).toHaveValue(updatedAddress),
    );
    await waitFor(() => expect(screen.getByText(updatedAddress)).toBeTruthy());
    await act(async () =>
      resolveBalance({ ...original, balancesAvailable: true, fuelBnb: '999' }),
    );
    expect(screen.getByText(updatedAddress)).toBeTruthy();
    expect(screen.queryByText('BNB 999')).toBeNull();
  });

  it('刷新后首次展开配置时显示最新的收款地址和打款地址', async () => {
    const original = await api.getWalletStatus();
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('归集加油钱包');
    expect(screen.queryByLabelText('收款地址')).toBeNull();
    expect(screen.queryByLabelText('打款地址')).toBeNull();

    const vaultAddress = `0x${'3'.repeat(40)}`;
    const withdrawAddress = `0x${'4'.repeat(40)}`;
    api.getWalletStatus.mockResolvedValue({
      ...original,
      balancesAvailable: true,
      withdrawAddress,
      tokens: [{ ...original.tokens[0], vaultAddress }],
    });
    fireEvent.click(screen.getByRole('button', { name: '查询钱包余额' }));
    await screen.findByText(vaultAddress);
    fireEvent.click(screen.getByText('平台收款地址'));
    expect(await screen.findByLabelText('收款地址')).toHaveValue(vaultAddress);
    const titles = screen.getAllByText('提现打款钱包');
    fireEvent.click(titles[titles.length - 1]);
    expect(await screen.findByLabelText('打款地址')).toHaveValue(
      withdrawAddress,
    );
    expect(screen.getByLabelText('私钥')).toHaveValue('');
  });

  it('其他管理员换地址后，余额和展示地址保持对应并保留编辑草稿', async () => {
    const original = await api.getWalletStatus();
    render(
      <App>
        <CollectionWalletsPage />
      </App>,
    );
    await screen.findByText('归集加油钱包');
    fireEvent.click(screen.getByText('平台收款地址', { exact: true }));
    const draft = `0x${'8'.repeat(40)}`;
    fireEvent.change(await screen.findByLabelText('收款地址'), {
      target: { value: draft },
    });
    const changedAddress = `0x${'9'.repeat(40)}`;
    api.getWalletStatus.mockResolvedValue({
      ...original,
      balancesAvailable: true,
      tokens: [
        {
          ...original.tokens[0],
          vaultAddress: changedAddress,
          vaultBalance: '123',
        },
      ],
    });
    fireEvent.click(screen.getByRole('button', { name: '查询钱包余额' }));
    expect(await screen.findByText(changedAddress)).toBeTruthy();
    expect(screen.getByText('余额 123')).toBeTruthy();
    expect(screen.getByLabelText('收款地址')).toHaveValue(draft);
  });
});
