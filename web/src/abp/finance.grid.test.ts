import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { businessGridQueries, gridScope } from './businessGrid';
import {
  createAccount,
  deleteAccount,
  financeGridQueries,
  getAccounts,
  getBalanceProjections,
  getVouchers,
  setAccountActive,
  updateAccount,
} from './finance';
import type { GridQuery } from './gridQuery';
import { STORAGE_KEYS } from './storageKeys';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));

const page: GridQuery = {
  skipCount: 0,
  maxResultCount: 20,
  sort: [],
  filters: [],
};
const signal = new AbortController().signal;

describe('演示账务网格', () => {
  beforeEach(() => {
    localStorage.setItem(STORAGE_KEYS.financeUseMock, '1');
  });

  afterEach(() => {
    localStorage.removeItem(STORAGE_KEYS.financeUseMock);
    expect(request).not.toHaveBeenCalled();
  });

  const account = {
    code: '9701',
    name: '临时科目',
    type: 'Expense',
    normalSide: 'Debit',
  } as const;
  it.each([
    ['更新', () => updateAccount('missing', account)],
    ['停用', () => setAccountActive('missing', false)],
    ['删除', () => deleteAccount('missing')],
  ] as const)('%s不存在的科目时返回科目缺失', async (_, change) => {
    await expect(change()).rejects.toMatchObject({
      response: { status: 404 },
      info: { code: 'Finance:AccountNotFound' },
    });
  });

  it('编辑、停用、删除都只作用于指定科目，系统科目不可删除', async () => {
    const { id } = await createAccount(account);
    await updateAccount(id, { ...account, name: '交通费' });
    await setAccountActive(id, false);
    expect((await getAccounts({ code: '9701' })).items).toMatchObject([
      { id, name: '交通费', isActive: false, enabled: false },
    ]);
    await expect(deleteAccount('a1')).rejects.toMatchObject({
      info: { code: 'Finance:Account:SystemReadOnly' },
    });
    await deleteAccount(id);
    expect((await getAccounts({ code: '9701' })).totalCount).toBe(0);
    expect((await getAccounts({ code: '1002' })).items).toMatchObject([
      { id: 'a1' },
    ]);
  });

  it.each([
    ['amount', 'eq', '20', ['adj-2']],
    ['amount', 'ne', '20', ['adj-1', 'adj-3', 'adj-4', 'adj-5']],
    ['amount', 'gt', '15', ['adj-1', 'adj-2']],
    ['amount', 'gte', '15', ['adj-1', 'adj-2', 'adj-4']],
    ['amount', 'lt', '10', ['adj-5']],
    ['amount', 'lte', '10', ['adj-3', 'adj-5']],
    ['status', 'contains', 'enD', ['adj-2', 'adj-3']],
    ['status', 'notContains', 'ENd', ['adj-1', 'adj-4', 'adj-5']],
    ['status', 'startsWith', 'rEJ', ['adj-4', 'adj-5']],
    ['status', 'endsWith', 'FT', ['adj-1']],
  ] as const)('调账筛选 %s %s %s', async (field, op, value, expected) => {
    const result = await financeGridQueries.adjustments(
      {
        ...page,
        filters: [{ field, join: 'and', conditions: [{ op, value }] }],
      },
      signal,
    );
    expect(result.items.map((item) => item.id)).toEqual(expected);
  });

  it('区间包含两端，同组可任选，跨组必须同时命中，排序后再分页', async () => {
    const result = await financeGridQueries.adjustments(
      {
        ...page,
        filters: [
          {
            field: 'amount',
            join: 'and',
            conditions: [{ op: 'between', value: '10', valueTo: '20' }],
          },
          {
            field: 'status',
            join: 'or',
            conditions: [
              { op: 'eq', value: 'Draft' },
              { op: 'eq', value: 'Pending' },
            ],
          },
        ],
        sort: [{ field: 'amount', direction: 'asc' }],
        skipCount: 1,
        maxResultCount: 1,
      },
      signal,
    );
    expect(result.totalCount).toBe(2);
    expect(result.items.map((item) => item.amount)).toEqual([20]);
  });

  it('仅指定日期时覆盖当天的所有时分秒', async () => {
    const result = await financeGridQueries.vouchers(
      {
        ...page,
        filters: [
          {
            field: 'creationTime',
            join: 'and',
            conditions: [{ op: 'eq', value: '2026-10-12' }],
          },
        ],
      },
      signal,
    );
    expect(result.items.map((item) => item.id)).toEqual(['v2']);
  });

  it('凭证链接中的时区加号不丢失，时间范围包含起点且排除终点', async () => {
    const scope = gridScope({
      startTime: '2026-10-10T08:00:00+08:00',
      endTime: '2026-10-12T09:00:00+08:00',
    });
    const result = await financeGridQueries.vouchers(page, signal, scope);
    expect(result.items.map((item) => item.id)).toEqual(['v1']);
  });

  it.each([
    [false, ['rc-1']],
    [true, ['rc-1', 'rc-0']],
  ] as const)(
    '对账记录按 includeDemo=%s 区分范围',
    async (includeDemo, expected) => {
      const result = await financeGridQueries.reconciles(
        page,
        signal,
        gridScope({ includeDemo }),
      );
      expect(result.items.map((item) => item.id)).toEqual(expected);
    },
  );

  it('余额范围与关键字同时生效，用户列与金额按网格格式返回', async () => {
    const result = await businessGridQueries.balances(
      { ...page, keyword: ' cNy ' },
      signal,
      gridScope({ agentId: 'ag-2' }),
    );
    expect(result.items).toMatchObject([
      {
        ownerId: 'u-2',
        userDisplayName: '用户乙',
        available: '40',
        frozen: '0',
      },
    ]);
  });

  it.each([
    ['科目', getAccounts],
    ['凭证', getVouchers],
    ['余额', getBalanceProjections],
  ] as const)(
    '%s列表返回独立分页结果，调用方清空列表后可再次查询',
    async (_, load) => {
      const first = await load();
      const ids = first.items.map((item) => item.id);
      expect(ids.length).toBeGreaterThan(0);
      first.items.length = 0;
      const again = await load();
      expect(again.items.map((item) => item.id)).toEqual(ids);
    },
  );
});
