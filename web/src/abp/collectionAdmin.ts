import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';
import type { PagedResult } from './types';

const BASE = '/api/app/collection-balance-admin';
const PAYMENTS_BASE = '/api/app/collection-payment-admin';
const PAYMENT_OPERATIONS = '/api/app/collection-payments';
const REFUNDS_BASE = '/api/app/collection-refunds';

export interface CollectionPaymentAdminDto {
  id: string;
  collectionNo: string;
  businessType: string;
  businessId: string;
  userId: string;
  userDisplayName?: string | null;
  channel: string;
  currency: string;
  amount: string;
  status: string;
  statusNote: string | null;
  channelResultUnknown: boolean;
  expiresAt: string | null;
  channelTradeNo: string | null;
  completedAt: string | null;
  creationTime: string;
}

export function getCollectionPayments(params: {
  skipCount: number;
  maxResultCount: number;
  filter?: string;
  status?: string;
  channel?: string;
}): Promise<PagedResult<CollectionPaymentAdminDto>> {
  return request(PAYMENTS_BASE, {
    params: {
      SkipCount: params.skipCount,
      MaxResultCount: params.maxResultCount,
      Filter: params.filter,
      Status: params.status,
      Channel: params.channel,
    },
  });
}

export function getCollectionPayment(
  id: string,
): Promise<CollectionPaymentAdminDto> {
  return request(`${PAYMENTS_BASE}/${id}`);
}

export interface CollectionRefundDto {
  id: string;
  collectionId: string;
  requestId: string;
  merchantRefundNo: string;
  channelRefundNo: string | null;
  channel: number;
  amount: string;
  currency: number;
  status: number | 'Pending' | 'Succeeded' | 'Failed';
  channelResultUnknown: boolean;
  statusNote: string | null;
  creationTime: string;
  succeededAt: string | null;
}

export interface RequestCollectionRefundInput {
  collectionId: string;
  requestId: string;
  amount: string;
  currency: number;
}

export function queryCollectionPayment(
  id: string,
): Promise<CollectionPaymentAdminDto> {
  return request(`${PAYMENT_OPERATIONS}/${id}/query`, { method: 'POST' });
}

export function getCollectionRefunds(
  collectionId: string,
): Promise<CollectionRefundDto[]> {
  return request(`${PAYMENT_OPERATIONS}/${collectionId}/refunds`);
}

export function requestCollectionRefund(
  input: RequestCollectionRefundInput,
): Promise<CollectionRefundDto> {
  return request(REFUNDS_BASE, {
    method: 'POST',
    data: input,
    skipErrorHandler: true,
  });
}

export function queryCollectionRefund(
  id: string,
): Promise<CollectionRefundDto> {
  return request(`${REFUNDS_BASE}/${id}/query`, { method: 'POST' });
}

export type MemberBalanceDto = {
  currency: string;
  balance: string;
  frozen: string;
  total: string;
};

export type MemberBalanceAccountDto = {
  userId: string;
  usdtBalance: string;
  usdtFrozen: string;
  usdcBalance: string;
  usdcFrozen: string;
  updatedAt: string;
};

export type MemberBalanceGridRowDto = MemberBalanceAccountDto & {
  userDisplayName?: string | null;
  userName: string | null;
  email: string | null;
};

export function queryMemberBalanceAccounts(
  input: GridQuery,
  signal: AbortSignal,
): Promise<PagedResult<MemberBalanceGridRowDto>> {
  return postGridQuery<MemberBalanceGridRowDto>(
    `${BASE}/member-balance-accounts/query`,
    input,
    signal,
  );
}

export async function getMemberBalanceAccounts(params: {
  skipCount?: number;
  maxResultCount?: number;
}): Promise<PagedResult<MemberBalanceAccountDto>> {
  return request(`${BASE}/member-balance-accounts`, {
    params: {
      SkipCount: params.skipCount,
      MaxResultCount: params.maxResultCount,
    },
  });
}

export type BalanceTxnDto = {
  id: string;
  action: string;
  currency: string;
  amount: string;
  balanceAfter: string;
  creationTime: string;
  businessType?: string;
  businessId?: string;
  refTxnId?: string;
  txHash?: string;
  depositOrderId: string | null;
};

export async function getMemberBalances(
  userId: string,
): Promise<{ items: MemberBalanceDto[]; userDisplayName?: string | null }> {
  return request(`${BASE}/member-balances/${userId}`);
}

export async function getMemberTxns(params: {
  userId: string;
  skipCount?: number;
  maxResultCount?: number;
  txnId?: string;
  withdrawalId?: string;
}): Promise<PagedResult<BalanceTxnDto>> {
  return request(`${BASE}/member-txns/${params.userId}`, {
    params: {
      SkipCount: params.skipCount,
      MaxResultCount: params.maxResultCount,
      ...(params.txnId ? { TxnId: params.txnId } : {}),
      ...(params.withdrawalId ? { WithdrawalId: params.withdrawalId } : {}),
    },
  });
}

export const BALANCE_ACTION_LABELS: Record<
  string,
  { color: string; text: string }
> = {
  DepositCredit: { color: 'success', text: '充值入账' },
  BusinessDebit: { color: 'warning', text: '业务扣款' },
  DebitReverse: { color: 'processing', text: '扣款回冲' },
  ManualAdjust: { color: 'blue', text: '人工调账' },
  WithdrawFreeze: { color: 'orange', text: '提现冻结' },
  WithdrawUnfreeze: { color: 'cyan', text: '提现解冻' },
  WithdrawSettle: { color: 'purple', text: '提现出账' },
  WithdrawRefund: { color: 'default', text: '提现退款' },
};

export interface StatusBucketDto {
  status: string;
  currency?: string;
  count: number;
  total: string;
}

interface UserBalanceBucketDto {
  currency: string;
  balance: string;
  frozen: string;
}

export type VaultReconciliationStatus =
  | 'Legacy'
  | 'Balanced'
  | 'Surplus'
  | 'TimingDifference'
  | 'Shortfall'
  | 'Inconclusive';

export interface VaultCheckLatestDto {
  symbol: string;
  vaultBalance: string;
  userTotal: string;
  difference: string;
  reconciliationStatus: VaultReconciliationStatus;
  referenceBlock: number | null;
  referenceVaultAddress: string | null;
  pendingCredit: string | null;
  postedAfterBlock: string | null;
  reconciledDifference: string | null;
  checkedAt: string;
}

export interface TreasuryDashboardDto {
  generatedAt: string;
  depositByStatus: StatusBucketDto[];
  withdrawByStatus: StatusBucketDto[];
  heldDepositCount: number;
  heldDepositTotal: string;
  depositTodayCount: number;
  depositTodayAmount: string;
  withdrawTodayCount: number;
  withdrawTodayAmount: string;
  depositFeeTotal: string;
  withdrawFeeTotal: string;
  withdrawFees?: { currency: string; amount: string }[];
  withdrawInFlightAmount: string;
  withdrawInFlight?: { currency: string; amount: string }[];
  userBalances: UserBalanceBucketDto[];
  vaultChecks: VaultCheckLatestDto[];
}

export async function getTreasuryDashboard(): Promise<TreasuryDashboardDto> {
  return request(`${BASE}/dashboard`);
}
