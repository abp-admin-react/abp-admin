import { request } from '@umijs/max';
import type { BalanceTxnDto, MemberBalanceDto as MyBalanceDto } from './collectionAdmin';

export const COLLECTION_CHANNELS = [
  { value: 'WechatNative', label: '微信 Native' },
  { value: 'AlipayPrecreate', label: '支付宝当面付' },
  { value: 'StripeCheckout', label: 'Stripe Checkout' },
] as const;

export const COLLECTION_CURRENCIES = [
  { value: 'Cny', label: 'CNY' },
  { value: 'Usd', label: 'USD' },
  { value: 'Usdt', label: 'USDT' },
  { value: 'Usdc', label: 'USDC' },
] as const;

export const COLLECTION_STATUSES = [
  { value: 'Pending', label: '等待中' },
  { value: 'Completed', label: '已完成' },
  { value: 'Closed', label: '已关闭' },
  { value: 'ChannelFailed', label: '渠道失败' },
] as const;

export type { MyBalanceDto, BalanceTxnDto };
export { BALANCE_ACTION_LABELS } from './collectionAdmin';

export async function getMyBalances(): Promise<MyBalanceDto[]> {
  const result = await request<{ items: MyBalanceDto[] }>('/api/app/collection-balance/my-balances');
  return result.items ?? [];
}
