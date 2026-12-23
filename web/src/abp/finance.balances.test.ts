import { beforeEach, describe, expect, it, vi } from 'vitest';
import { getBalanceProjections } from './finance';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));

describe('真实账簿的余额汇总', () => {
  beforeEach(() => {
    localStorage.clear();
    request.mockReset();
  });

  const subRows = [
    {
      accountCode: '2201',
      ownerType: 1,
      ownerId: 'u-1',
      currency: 'USDT',
      balance: 5000,
    },
    {
      accountCode: '2202',
      ownerType: 1,
      ownerId: 'u-1',
      currency: 'USDT',
      balance: 100,
    },
    {
      accountCode: '2205',
      ownerType: 1,
      ownerId: 'u-2',
      currency: 'CNY',
      balance: 810,
    },
    {
      accountCode: '1001',
      ownerType: 0,
      ownerId: '',
      currency: 'USDT',
      balance: 5000,
    },
  ];

  it('用户行按 (用户,币种) 聚合并填三列；平台行保留且 ownerName=科目码', async () => {
    request.mockResolvedValue({ totalCount: subRows.length, items: subRows });
    const { items } = await getBalanceProjections({
      skipCount: 0,
      maxResultCount: 20,
    });

    const u1 = items.find((x) => x.ownerId === 'u-1');
    expect(u1).toMatchObject({
      available: 5000,
      frozen: 100,
      prepayment: 0,
      ledgerDerived: 5100,
    });

    const u2 = items.find((x) => x.ownerId === 'u-2');
    expect(u2).toMatchObject({ prepayment: 810, available: 0 });

    const platform = items.find((x) => x.ownerId === '');
    expect(platform).toMatchObject({ ownerName: '1001', available: 5000 });
  });

  it('同一用户的可用和冻结子户跨页时先汇总再分页', async () => {
    const filler = Array.from({ length: 199 }, (_, i) => ({
      accountCode: '2201',
      ownerType: 1,
      ownerId: `fill-${i}`,
      currency: 'USDT',
      balance: 1,
    }));
    const all = [...filler, ...subRows];
    request.mockImplementation(
      async (_url: string, { params: { SkipCount, MaxResultCount } }) => {
        return {
          totalCount: all.length,
          items: all.slice(SkipCount, SkipCount + MaxResultCount),
        };
      },
    );
    const result = await getBalanceProjections({
      skipCount: 199,
      maxResultCount: 1,
    });
    expect(request).toHaveBeenCalledTimes(2);
    expect(result.totalCount).toBe(202);
    expect(result.items).toMatchObject([
      { ownerId: 'u-1', available: 5000, frozen: 100, ledgerDerived: 5100 },
    ]);
  });

  it('同名用户不同币种不混算，服务端总数偏大时遇到短页停止', async () => {
    request.mockResolvedValue({
      totalCount: 500,
      items: [subRows[0], { ...subRows[1], currency: 'CNY' }, subRows[2]],
    });
    const result = await getBalanceProjections({ filter: 'U-1' });
    expect(request).toHaveBeenCalledOnce();
    expect(result.items).toMatchObject([
      { currency: 'USDT', available: 5000, frozen: 0 },
      { currency: 'CNY', available: 0, frozen: 100 },
    ]);
  });
});
