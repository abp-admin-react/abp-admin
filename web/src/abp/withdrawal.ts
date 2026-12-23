import { request } from '@umijs/max';
import type { PagedResult } from './types';

const BASE = '/api/app/collection-withdraw-admin';

const WD_REQ = { skipErrorHandler: true } as const;

export type WithdrawOrderDto = {
  id: string;
  userId: string;
  userDisplayName?: string | null;
  currency: string;
  networkName: string;
  toAddress: string;
  amount: string;
  fee: string;
  actualAmount: string;
  status: string;
  txHash?: string;
  broadcastSenderAddress?: string | null;
  retryCount: number;
  failReason?: string;
  auditRemark?: string;
  auditTime?: string;
  completeTime?: string;
  creationTime: string;
};

export type WithdrawStatusDto = {
  enabled: boolean;
  halt: boolean;
  minAmount: string;
  feeRate: string;
  maxDailyAmount: string;
  maxDailyCount: string;
  autoApproveMaxAmount: string;
  pendingCount: number;
  processingCount: number;
  broadcastingCount: number;
  broadcastFailedCount: number;
};

export type WithdrawHotWalletStatusDto = {
  configured: boolean;
  address?: string;
  usdtFloor: string;
  minBnb: string;
  bnb: string;
  breakerOpen: boolean;
  tokenBalances: Record<string, string>;
};

export type WithdrawOpeningBackfillResultDto = {
  users: number;
  posted: number;
  skipped: number;
};

export type HotWalletTxnDto = {
  id: string;
  symbol: string;
  txHash: string;
  logIndex: number;
  from: string;
  to: string;
  direction: string;
  amount?: string;
  rawAmount: string;
  blockNumber: number;
  status: string;
  matchedWithdrawId?: string;
  ackedBy?: string;
  ackedAt?: string;
  ackNote?: string;
  creationTime: string;
};

export type HotWalletWatchStatusDto = {
  anomalyOpenCount: number;
  tokens: {
    symbol: string;
    lastScannedBlock?: number;
    lastScanAt?: string;
    lastError?: string;
  }[];
};

export const HW_TXN_STATUS_LABELS: Record<
  string,
  { color: string; text: string }
> = {
  Matched: { color: 'success', text: '已匹配' },
  ExternalIn: { color: 'cyan', text: '外部转入' },
  Anomaly: { color: 'error', text: '未匹配出账' },
  Acked: { color: 'default', text: '已确认' },
};

export const HW_DIRECTION_LABELS: Record<
  string,
  { color: string; text: string }
> = {
  Out: { color: 'volcano', text: '出' },
  In: { color: 'geekblue', text: '入' },
};

export const WD_STATUS_LABELS: Record<string, { color: string; text: string }> =
  {
    Pending: { color: 'processing', text: '待审核' },
    Processing: { color: 'cyan', text: '待广播' },
    Broadcasting: { color: 'orange', text: '广播中' },
    Completed: { color: 'success', text: '已完成' },
    Rejected: { color: 'default', text: '已拒绝' },
    BroadcastFailed: { color: 'error', text: '广播失败' },
    Cancelled: { color: 'default', text: '已撤单' },
  };

export async function getWithdrawals(params: {
  skipCount?: number;
  maxResultCount?: number;
  status?: string;
  userId?: string;
  withdrawalId?: string;
}): Promise<PagedResult<WithdrawOrderDto>> {
  return request(`${BASE}/withdrawals`, {
    params: {
      SkipCount: params.skipCount ?? 0,
      MaxResultCount: params.maxResultCount ?? 20,
      Status: params.status,
      UserId: params.userId,
      WithdrawalId: params.withdrawalId,
    },
  });
}

export async function getWithdrawStatus(
  signal?: AbortSignal,
): Promise<WithdrawStatusDto> {
  return request(`${BASE}/status`, { signal });
}

export async function getHotWallet(
  signal?: AbortSignal,
): Promise<WithdrawHotWalletStatusDto> {
  return request(`${BASE}/hot-wallet`, { signal });
}

export async function getHotWalletWatchStatus(
  signal?: AbortSignal,
): Promise<HotWalletWatchStatusDto> {
  return request(`${BASE}/hot-wallet-watch-status`, { signal });
}

export async function getHotWalletTxns(params: {
  skipCount?: number;
  maxResultCount?: number;
  status?: string;
  direction?: string;
}): Promise<PagedResult<HotWalletTxnDto>> {
  return request(`${BASE}/hot-wallet-txns`, { params });
}

export async function approveWithdraw(
  id: string,
  remark?: string,
): Promise<void> {
  await request(`${BASE}/approve`, {
    method: 'POST',
    data: { id, remark },
    ...WD_REQ,
  });
}

export async function rejectWithdraw(
  id: string,
  remark: string,
): Promise<void> {
  await request(`${BASE}/reject`, {
    method: 'POST',
    data: { id, remark },
    ...WD_REQ,
  });
}

export async function refundWithdraw(
  id: string,
  remark: string,
): Promise<void> {
  await request(`${BASE}/refund`, {
    method: 'POST',
    data: { id, remark },
    ...WD_REQ,
  });
}

export async function retryWithdraw(id: string): Promise<void> {
  await request(`${BASE}/${id}/retry`, { method: 'POST', ...WD_REQ });
}

export async function completeWithdraw(
  id: string,
  txHash: string,
): Promise<void> {
  await request(`${BASE}/${id}/complete?txHash=${encodeURIComponent(txHash)}`, {
    method: 'POST',
    ...WD_REQ,
  });
}

export async function setWithdrawVault(
  address: string,
  privateKey: string,
  networkId?: string,
): Promise<void> {
  await request(`${BASE}/set-withdraw-vault`, {
    method: 'POST',
    data: { address, privateKey, ...(networkId ? { networkId } : {}) },
    ...WD_REQ,
  });
}

export async function backfillOpening(): Promise<WithdrawOpeningBackfillResultDto> {
  return request(`${BASE}/backfill-opening`, { method: 'POST', ...WD_REQ });
}

export async function ackHotWalletTxn(
  id: string,
  note?: string,
): Promise<void> {
  await request(`${BASE}/${id}/ack-hot-wallet-txn`, {
    method: 'POST',
    params: note ? { note } : undefined,
    ...WD_REQ,
  });
}

export async function setWithdrawEnabled(enabled: boolean): Promise<void> {
  await request(`${BASE}/set-withdraw-enabled`, {
    method: 'POST',
    params: { enabled },
    ...WD_REQ,
  });
}

export async function setWithdrawHalt(halt: boolean): Promise<void> {
  await request(`${BASE}/set-withdraw-halt`, {
    method: 'POST',
    params: { halt },
    ...WD_REQ,
  });
}
