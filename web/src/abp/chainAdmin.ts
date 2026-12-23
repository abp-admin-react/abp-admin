import { request } from '@umijs/max';
import type { VaultCheckLatestDto } from './collectionAdmin';
import type { PagedResult } from './types';


export interface TokenStatusDto {
  id: string;
  symbol: string;
  contractAddress: string;
  minDeposit: string;
  vaultAddress?: string;
  lastScannedBlock?: number;
  lastScanAt?: string;
  isEnabled: boolean;
  blocksBehind?: number;
  lastScanProvider: string | null;
  lastScanProviderAt: string | null;
  lastScanFailure: string | null;
  scanReplayFromBlock: number | null;
}

export interface NetworkStatusDto {
  id: string;
  network: string;
  chainId: number;
  hasMnemonic: boolean;
  rpcUrlMasked?: string;
  nodeLogResultCap?: number;
  latestChainHead?: number;
  scanHeartbeatAt?: string;
  sweepHeartbeatAt?: string;
  scanBehindAlertedAt?: string;
  sweepStuckAlertedAt?: string;
  gasLowAlertedAt?: string;
  scanEnabled: boolean;
  sweepEnabled: boolean;
  hotWalletWatchEnabled: boolean;
  depositFeeRate: number;
  estimatedArrivalMinutes: number | null;
  autoCreditMaxAmount: string;
  heldDepositCount: number;
  heldDepositTotal: string;
  tokens: TokenStatusDto[];
}

export interface DepositOrderListDto {
  id: string;
  txHash: string;
  logIndex: number;
  userId: string;
  userDisplayName?: string | null;
  toAddress: string;
  fromAddress: string;
  amount?: string;
  fee?: string;
  actualAmount?: string;
  rawAmount: string;
  symbol: string;
  networkName: string;
  blockNumber: number;
  status: string;
  sweepTaskId?: string;
  balanceTxnId: string | null;
  manuallyReleased: boolean;
  creationTime: string;
}

export interface SweepTaskListDto {
  id: string;
  symbol: string;
  userId: string;
  address: string;
  addressIndex: number;
  amount: string;
  status: string;
  retryable: boolean;
  failReason?: string;
  txHash?: string;
  nonceUsed?: number;
  gasTxHash?: string;
  statusChangedAt: string;
  creationTime: string;
}

export interface VaultCheckListDto extends VaultCheckLatestDto {
  id: string;
}

export interface ChainApiKeyDto {
  id: string;
  provider: string;
  label?: string;
  maskedKey: string;
  isEnabled: boolean;
  lastUsedAt?: string;
  consecutiveFailures: number;
  creationTime: string;
}

export interface ChainApiKeysDto {
  rpcKeys: ChainApiKeyDto[];
  etherscanKeys: ChainApiKeyDto[];
  rpcFallbackMasked?: string;
  etherscanFallbackPresent: boolean;
}

export interface AnkrBalanceDto {
  status: 'notConfigured' | 'available' | 'unavailable';
  credits: string | null;
  balanceUsd: string | null;
  checkedAt: string | null;
}

export interface TestNodeCredentialDto {
  passed: boolean;
  message: string;
  credits: string | null;
  balanceUsd: string | null;
}

const BASE = '/api/app/collection-network-admin';

export interface CollectionNetworkSummaryDto {
  id: string;
  name: string;
  chainId: number;
  rpcConfigured: boolean;
  hasMnemonic: boolean;
  latestChainHead: number | null;
  scanHeartbeatAt: string | null;
  depositFeeRate: number;
  autoCreditMaxAmount: string;
}

interface CollectionWalletTokenDto {
  symbol: string;
  vaultAddress: string | null;
  vaultBalance: string | null;
  withdrawBalance: string | null;
}

export interface CollectionWalletStatusDto {
  networkId: string;
  networkName: string;
  hasMnemonic: boolean;
  fuelAddress: string | null;
  fuelBnb: string | null;
  withdrawAddress: string | null;
  hasWithdrawKey: boolean;
  isWithdrawalNetwork: boolean;
  withdrawalNetworkName: string | null;
  withdrawBnb: string | null;
  balancesAvailable: boolean;
  tokens: CollectionWalletTokenDto[];
}

export interface ConfigureNetworkInput {
  networkId: string;
  rpcUrl?: string | null;
  nodeLogResultCap?: number | null;
  depositFeeRate: string;
  autoCreditMaxAmount: string;
  estimatedArrivalMinutes?: number | null;
}

export interface ChainRuntimeSettingsDto {
  chainRoundBudgetSeconds: number;
  withdrawRoundBudgetSeconds: number;
  alertRecipientUserIds: string[];
  useLegacyExplorerFallback: boolean;
  hasEncryptionKey: boolean;
}

export type ChainRuntimeSettingsInput = Omit<
  ChainRuntimeSettingsDto,
  'hasEncryptionKey'
>;

export function getChainRuntimeSettings(): Promise<ChainRuntimeSettingsDto> {
  return request(`${BASE}/runtime-settings`);
}

export function updateChainRuntimeSettings(
  data: ChainRuntimeSettingsInput,
): Promise<ChainRuntimeSettingsDto> {
  return request(`${BASE}/runtime-settings`, { method: 'PUT', data });
}

export function initializeChainCredentialEncryption(): Promise<void> {
  return request(`${BASE}/initialize-encryption`, { method: 'POST' });
}

export function getNetworks(): Promise<CollectionNetworkSummaryDto[]> {
  return request(`${BASE}/networks`);
}

export function getWalletNetworks(): Promise<CollectionNetworkSummaryDto[]> {
  return request('/api/app/collection-wallet-admin/networks');
}

export function getWalletStatus(
  networkId: string,
  includeBalances = false,
): Promise<CollectionWalletStatusDto> {
  return request(`/api/app/collection-wallet-admin/${networkId}`, {
    params: { IncludeBalances: includeBalances },
  });
}

export function configureNetwork(input: ConfigureNetworkInput): Promise<void> {
  return request(`${BASE}/configure-network`, { method: 'POST', data: input });
}

export interface TransactionRpcDto {
  rpcUrlMasked: string | null;
}

export function getTransactionRpc(
  networkId: string,
): Promise<TransactionRpcDto> {
  return request(`${BASE}/transaction-rpc`, {
    params: { NetworkId: networkId },
  });
}

export function configureTransactionRpc(input: {
  networkId: string;
  rpcUrl?: string | null;
  clearRpcUrl?: boolean;
}): Promise<TransactionRpcDto> {
  return request(`${BASE}/transaction-rpc`, { method: 'POST', data: input });
}

export function configureNetworkToken(input: {
  networkId: string;
  tokenId: string;
  minDeposit: string;
  isEnabled: boolean;
}): Promise<void> {
  return request(`${BASE}/configure-token`, { method: 'POST', data: input });
}

export function createNetworkApiKey(input: {
  networkId: string;
  provider: string;
  key: string;
  label?: string;
}): Promise<ChainApiKeyDto> {
  return request(`${BASE}/add-api-key`, { method: 'POST', data: input });
}

export async function getNetworkStatus(
  networkId?: string,
): Promise<NetworkStatusDto> {
  return request(`${BASE}/status`, { params: { NetworkId: networkId } });
}

export function testNodeCredential(input: {
  networkId: string;
  provider: 'RpcBsc' | 'AnkrPlatform' | 'EtherscanV2';
  key?: string | null;
  keyId?: string | null;
  group?: string | null;
}): Promise<TestNodeCredentialDto> {
  return request(`${BASE}/test-node-credential`, {
    method: 'POST',
    data: input,
    skipErrorHandler: true,
  });
}

export async function getDepositOrders(params: {
  skipCount?: number;
  maxResultCount?: number;
  status?: string;
  symbol?: string;
  depositId?: string;
  sweepTaskId?: string;
}): Promise<PagedResult<DepositOrderListDto>> {
  return request(`${BASE}/deposit-orders`, {
    params: {
      SkipCount: params.skipCount,
      MaxResultCount: params.maxResultCount,
      Status: params.status,
      Symbol: params.symbol,
      DepositId: params.depositId,
      ...(params.sweepTaskId ? { SweepTaskId: params.sweepTaskId } : {}),
    },
  });
}

export async function getSweepTasks(params: {
  skipCount?: number;
  maxResultCount?: number;
  status?: string;
  sweepTaskId?: string;
}): Promise<PagedResult<SweepTaskListDto>> {
  return request(`${BASE}/sweep-tasks`, {
    params: {
      SkipCount: params.skipCount,
      MaxResultCount: params.maxResultCount,
      Status: params.status,
      ...(params.sweepTaskId ? { SweepTaskId: params.sweepTaskId } : {}),
    },
  });
}

export async function approveLargeDeposit(id: string): Promise<void> {
  await request(`${BASE}/${id}/approve-large-deposit`, { method: 'POST' });
}

export async function retrySweepTask(id: string): Promise<void> {
  await request(`${BASE}/${id}/retry-sweep-task`, { method: 'POST' });
}

export async function setDepositPolicy(
  feeRate: string,
  autoCreditMaxAmount: string,
): Promise<void> {
  await request(`${BASE}/set-deposit-policy`, {
    method: 'POST',
    params: { feeRate, autoCreditMaxAmount },
  });
}

export async function setChainSwitches(params: {
  scanEnabled?: boolean;
  sweepEnabled?: boolean;
  hotWalletWatchEnabled?: boolean;
}): Promise<void> {
  await request(`${BASE}/set-chain-switches`, { method: 'POST', params });
}

export async function setVaultAddress(
  symbol: string,
  vaultAddress: string,
  networkId?: string,
): Promise<void> {
  await request(`${BASE}/set-vault-address`, {
    method: 'POST',
    params: { symbol, vaultAddress, NetworkId: networkId },
  });
}

export async function generateMnemonic(networkId?: string): Promise<string> {
  return request(`${BASE}/generate-mnemonic`, {
    method: 'POST',
    params: { NetworkId: networkId },
  });
}

export interface ImportLegacyWalletInput {
  mnemonic: string;
  addressIndexHighWaterMark: number;
  addresses: {
    userId: string | null;
    address: string;
    addressIndex: number;
    isActive: boolean | null;
  }[];
}

export interface ImportLegacyWalletResultDto {
  importedAddressCount: number;
  retiredAddressCount: number;
  addressIndexHighWaterMark: number;
  nextAddressIndex: number | null;
}

export function importLegacyWallet(
  networkId: string,
  data: ImportLegacyWalletInput,
): Promise<ImportLegacyWalletResultDto> {
  return request(`${BASE}/import-legacy-wallet`, {
    method: 'POST',
    params: { NetworkId: networkId },
    data,
    skipErrorHandler: true,
  });
}

export async function getApiKeys(networkId?: string): Promise<ChainApiKeysDto> {
  return request(`${BASE}/api-keys`, { params: { NetworkId: networkId } });
}

export async function removeApiKey(
  id: string,
  networkId?: string,
): Promise<void> {
  await request(`${BASE}/${id}/api-key`, {
    method: 'DELETE',
    params: { NetworkId: networkId },
  });
}

export async function setApiKeyEnabled(
  id: string,
  isEnabled: boolean,
  networkId?: string,
): Promise<void> {
  await request(`${BASE}/${id}/set-api-key-enabled`, {
    method: 'POST',
    params: { isEnabled, NetworkId: networkId },
  });
}

export const DEPOSIT_STATUS_LABELS: Record<
  string,
  { color: string; text: string }
> = {
  PendingConfirm: { color: 'processing', text: '待确认' },
  Confirmed: { color: 'cyan', text: '已确认/待归集' },
  SkippedBelowMinDeposit: { color: 'default', text: '低于最低额' },
  PrecisionOverflow: { color: 'warning', text: '超精度' },
  Sweeping: { color: 'orange', text: '归集中' },
  Swept: { color: 'success', text: '已入账' },
};

export function depositStatusLabel(row: DepositOrderListDto) {
  if (row.status === 'Confirmed' && !row.sweepTaskId && !row.manuallyReleased) {
    return { color: 'purple', text: '大额待放行' };
  }
  return (
    DEPOSIT_STATUS_LABELS[row.status] ?? { color: 'default', text: row.status }
  );
}

export const SWEEP_STATUS_LABELS: Record<
  string,
  { color: string; text: string }
> = {
  Queued: { color: 'default', text: '排队中' },
  Fueling: { color: 'orange', text: '打油中' },
  Sweeping: { color: 'processing', text: '归集中' },
  Swept: { color: 'success', text: '已完成' },
  Failed: { color: 'error', text: '失败' },
};
