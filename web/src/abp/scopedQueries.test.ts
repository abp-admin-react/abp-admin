import { beforeEach, describe, expect, it, vi } from 'vitest';
import { businessGridQueries, gridScope } from './businessGrid';
import type { GridQuery } from './gridQuery';
import {
  queryOpenIddictAuthorizations,
  queryOpenIddictTokens,
} from './openIddictTokens';
import {
  createWebhookSubscription,
  queryWebhookSendRecords,
  queryWebhookSubscriptions,
  updateWebhookSubscription,
} from './webhooks';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));

const query: GridQuery = {
  skipCount: 10,
  maxResultCount: 10,
  sort: [{ field: 'creationTime', direction: 'desc' }],
  filters: [
    {
      field: 'creationTime',
      join: 'and',
      conditions: [{ op: 'gte', value: '2026-01-01' }],
    },
  ],
};
const signal = new AbortController().signal;

beforeEach(() => {
  request.mockReset();
});

describe('业务网格请求范围', () => {
  it.each([
    [{ agentId: undefined, status: '', isDemo: null }, ''],
    [{ status: 0, isDemo: false, voucherId: '' }, '?status=0&isDemo=false'],
    [
      { userId: 'a+b=c&d', channel: '银 行' },
      '?userId=a%2Bb%3Dc%26d&channel=%E9%93%B6+%E8%A1%8C',
    ],
  ] as const)('查询参数 %j 的编码保留有效值', (scope, expected) => {
    expect(gridScope(scope)).toBe(expected);
  });

  it.each([
    ['orders', 'order-admin'],
    ['myOrders', 'order'],
    ['memberTxns', 'collection-balance-admin/member-txns'],
    ['myTxns', 'collection-balance/my-txns'],
  ] as const)('管理端和本人数据使用独立接口 %s', async (resource, path) => {
    await businessGridQueries[resource](query, signal, '?status=0');
    expect(request).toHaveBeenCalledExactlyOnceWith(
      `/api/app/${path}/query?status=0`,
      {
        method: 'POST',
        signal,
        skipErrorHandler: true,
        data: query,
      },
    );
  });

  it.each([
    ['tokens', queryOpenIddictTokens],
    ['authorizations', queryOpenIddictAuthorizations],
  ] as const)(
    'OpenIddict %s 追加应用和主体条件，忽略空筛选',
    async (resource, load) => {
      await load(
        { applicationId: 'app', status: '', subject: 'U+1', type: undefined },
        query,
        signal,
      );
      expect(request).toHaveBeenCalledExactlyOnceWith(
        `/api/app/open-iddict-token-admin/query-${resource}`,
        {
          method: 'POST',
          signal,
          skipErrorHandler: true,
          data: {
            ...query,
            filters: [
              query.filters[0],
              {
                field: 'applicationId',
                join: 'and',
                conditions: [{ op: 'eq', value: 'app' }],
              },
              {
                field: 'subject',
                join: 'and',
                conditions: [{ op: 'eq', value: 'U+1' }],
              },
            ],
          },
        },
      );
      expect(query.filters).toHaveLength(1);
    },
  );

  it.each([
    ['subscription', queryWebhookSubscriptions, 'id'],
    ['send-record', queryWebhookSendRecords, 'subscriptionId'],
  ] as const)(
    'Webhook %s 切换范围不污染原始筛选',
    async (resource, load, field) => {
      await load(query, signal, 'sub');
      await load(query, signal);
      const url = `/api/app/webhook-${resource}/query`;
      const options = { method: 'POST', signal, skipErrorHandler: true };
      expect(query.filters).toHaveLength(1);
      expect(request.mock.calls).toEqual([
        [
          url,
          {
            ...options,
            data: {
              ...query,
              filters: [
                ...query.filters,
                {
                  field,
                  join: 'and',
                  conditions: [{ op: 'eq', value: 'sub' }],
                },
              ],
            },
          },
        ],
        [url, { ...options, data: query }],
      ]);
    },
  );
});

describe('Webhook 订阅', () => {
  const input = {
    webhookUri: 'https://example.org/events',
    description: '退款通知',
    isActive: false,
    events: ['Refunded', 'Rejected'],
  };
  const payload = {
    WebhookUri: input.webhookUri,
    Description: input.description,
    IsActive: false,
    Events: ['Refunded', 'Rejected'],
  };

  it('创建时传入密钥且保留停用状态、事件顺序', async () => {
    await createWebhookSubscription({ ...input, secret: 'initial' });
    expect(request).toHaveBeenCalledExactlyOnceWith(
      '/api/app/webhook-subscription',
      {
        method: 'POST',
        data: { ...payload, Secret: 'initial' },
      },
    );
  });

  it.each([undefined, '', 'replacement'])(
    '编辑时保留密钥输入语义 %j',
    async (secret) => {
      await updateWebhookSubscription('sub', { ...input, secret });
      expect(request).toHaveBeenCalledExactlyOnceWith(
        '/api/app/webhook-subscription/sub',
        {
          method: 'PUT',
          data: { ...payload, Secret: secret },
        },
      );
    },
  );
});
