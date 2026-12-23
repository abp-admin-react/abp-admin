import { request } from '@umijs/max';
import type { PagedResult } from './types';


export type OrderDto = {
  id: string;
  orderNo: string;
  userId: string;
  userDisplayName?: string | null;
  orderType: string;
  subject: string;
  amount?: string;
  currency?: string;
  status: string;
  payChannel?: string;
  payAmount?: string;
  payCurrency?: string;
  paidAt?: string;
  channelTradeNo?: string;
  payNetwork?: string;
  fulfilledAt?: string;
  closedAt?: string;
  refundedAmount?: string;
  quoteId?: string;
  collectionId?: string;
  balanceTxnId?: string;
  expiresAt?: string;
  closeReason?: string;
  paymentAnomaly: boolean;
  creationTime: string;
  anomalyLines?: OrderAnomalyLineDto[];
};

type OrderAnomalyLineDto = {
  id: string;
  amount?: string;
  currency?: string;
  collectionId?: string;
  channelTradeNo?: string;
  note: string;
  creationTime: string;
};

export type CreateOrderInput = {
  subject: string;
  amount: string;
};

export type OrderListFilterDto = {
  orderType?: string;
  status?: string;
  hasAnomaly?: boolean;
  userId?: string;
  balanceTxnId?: string;
  skipCount?: number;
  maxResultCount?: number;
};

export type StartPayResultDto = {
  outcome: string;
  order: OrderDto;
  channelPayload?: string;
  collectionId?: string;
};

export type PayChannelCategory = 'Fiat' | 'Balance' | 'Chain';

export const PAY_CHANNEL_META: Record<
  string,
  { category: PayChannelCategory; label: string; color: string }
> = {
  WechatNative: { category: 'Fiat', label: '微信 Native', color: 'green' },
  AlipayPrecreate: { category: 'Fiat', label: '支付宝当面付', color: 'blue' },
  StripeCheckout: {
    category: 'Fiat',
    label: 'Stripe Checkout',
    color: 'purple',
  },
  BalanceUsdt: { category: 'Balance', label: '余额 USDT', color: 'default' },
  BalanceUsdc: { category: 'Balance', label: '余额 USDC', color: 'default' },
  ChainDeposit: { category: 'Chain', label: '链上充值', color: 'gold' },
};

export const currencyLabel = (c?: string) =>
  c === 'Usdt'
    ? 'USDT'
    : c === 'Usdc'
      ? 'USDC'
      : c === 'Cny'
        ? 'CNY'
        : c === 'Usd'
          ? 'USD'
          : (c ?? '');

export function payChannelLabel(
  order: Pick<
    OrderDto,
    'orderType' | 'payChannel' | 'payCurrency' | 'payNetwork'
  >,
): string | null {
  if (order.orderType === 'TopUp') {
    return ['链上充值', order.payNetwork, currencyLabel(order.payCurrency)]
      .filter(Boolean)
      .join(' · ');
  }
  if (!order.payChannel) return null;
  const meta = PAY_CHANNEL_META[order.payChannel];
  if (!meta) return order.payChannel;
  if (meta.category === 'Balance') {
    return `余额·${currencyLabel(order.payCurrency)}`;
  }
  return order.payCurrency
    ? `${meta.label}·${currencyLabel(order.payCurrency)}`
    : meta.label;
}

export const PAY_METHOD_GROUPS = [
  {
    groupLabel: '余额支付',
    methods: [
      { value: 'BalanceUsdt', label: PAY_CHANNEL_META.BalanceUsdt.label },
      { value: 'BalanceUsdc', label: PAY_CHANNEL_META.BalanceUsdc.label },
    ],
  },
  {
    groupLabel: '第三方支付',
    methods: [
      { value: 'WechatNative', label: '微信支付（扫码）' },
      { value: 'AlipayPrecreate', label: '支付宝（扫码）' },
      { value: 'StripeCheckout', label: 'Stripe（USD）' },
    ],
  },
];

export async function createOrder(data: CreateOrderInput) {
  return request<OrderDto>('/api/app/order', { method: 'POST', data });
}

function orderListParams(params: OrderListFilterDto, defaultPageSize: number) {
  return {
    OrderType: params.orderType,
    Status: params.status,
    HasAnomaly: params.hasAnomaly,
    UserId: params.userId,
    ...(params.balanceTxnId ? { BalanceTxnId: params.balanceTxnId } : {}),
    SkipCount: params.skipCount ?? 0,
    MaxResultCount: params.maxResultCount ?? defaultPageSize,
  };
}

export async function getMyOrders(params: OrderListFilterDto) {
  return request<PagedResult<OrderDto>>('/api/app/order', {
    method: 'GET',
    params: orderListParams(params, 10),
  });
}

export async function getOrder(id: string) {
  return request<OrderDto>(`/api/app/order/${id}`, { method: 'GET' });
}

export async function startPay(orderId: string, payMethod: string) {
  return request<StartPayResultDto>(`/api/app/order/start-pay/${orderId}`, {
    method: 'POST',
    params: { payMethod },
  });
}

export async function cancelOrder(id: string) {
  return request<OrderDto>(`/api/app/order/${id}/cancel`, { method: 'POST' });
}

export type OrderRefDto = {
  balanceTxnId: string;
  orderId: string;
  orderNo: string;
};

// 外部约束：ABP 按重复的 balanceTxnIds 键绑定参数。修改风险：改用数组括号会丢失流水编号。
export async function getOrderRefsByBalanceTxn(
  balanceTxnIds: string[],
  signal?: AbortSignal,
) {
  const qs = balanceTxnIds
    .map((id) => `balanceTxnIds=${encodeURIComponent(id)}`)
    .join('&');
  return request<OrderRefDto[]>(
    `/api/app/order/order-refs-by-balance-txn?${qs}`,
    {
      method: 'GET',
      signal,
    },
  );
}

export async function adminGetOrders(params: OrderListFilterDto) {
  return request<PagedResult<OrderDto>>('/api/app/order-admin', {
    method: 'GET',
    params: orderListParams(params, 200),
  });
}

export async function adminGetOrder(id: string) {
  return request<OrderDto>(`/api/app/order-admin/${id}`, { method: 'GET' });
}
