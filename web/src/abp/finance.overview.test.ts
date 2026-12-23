import { beforeEach, describe, expect, it, vi } from 'vitest';

const request = vi.fn();
vi.mock('@umijs/max', () => ({ request: (...a: unknown[]) => request(...a) }));

import { getFinanceOverview } from './finance';

describe('overview live DTO normalization', () => {
  beforeEach(() => {
    request.mockReset().mockResolvedValue({
      todayIncome: 188,
      todayExpense: 20,
      isBalanced: false,
      unreconciledCount: 3,
      availableTotal: 160,
      frozenTotal: 30,
      unearnedTotal: 80,
      recognizedIncomeTotal: 55,
    });
  });

  it('字段名对齐 + isBalanced=false 透传为不平衡', async () => {
    const o = await getFinanceOverview();
    expect(o).toEqual({
      todayIn: 188,
      todayOut: 20,
      balanced: false,
      unreconciledCount: 3,
      availableTotal: 160,
      frozenTotal: 30,
      prepaymentTotal: 80,
      recognizedIncome: 55,
      currencyTotals: [],
    });
  });

  it('isBalanced 缺省按平衡处理（!== false），数值缺省归 0', async () => {
    request.mockResolvedValueOnce({});
    const o = await getFinanceOverview();
    expect(o.balanced).toBe(true);
    expect(o.todayIn).toBe(0);
    expect(o.unreconciledCount).toBe(0);
  });
});
