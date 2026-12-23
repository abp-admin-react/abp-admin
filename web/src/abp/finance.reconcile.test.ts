import { expect, it, vi } from 'vitest';
import { getReconcileRuns } from './finance';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));
it('对账快照保留高精度差额，旧批次缺失明细时不误判为平账', async () => {
  request.mockResolvedValueOnce({
    items: [
      {
        id: 'known',
        hasDiff: true,
        diffJson:
          '{"debit":1.000000000000000001,"credit":1,"unbalanced":true,"projectionDiffs":[{"SubAccountId":"ledger-a","Expected":1.000000000000000001,"Actual":1,"Diff":-0.000000000000000001}]}',
      },
      { id: 'unknown', hasDiff: true, diffJson: 'invalid' },
      {
        id: 'clean',
        hasDiff: false,
        diffJson: '{"unbalanced":false,"projectionDiffs":[]}',
      },
    ],
    totalCount: 3,
  });
  const { items } = await getReconcileRuns();
  expect(items[0]).toMatchObject({
    diffCount: 2,
    debit: '1.000000000000000001',
    credit: '1',
    unbalanced: true,
    projectionDiffs: [
      {
        subAccountId: 'ledger-a',
        expected: '1.000000000000000001',
        actual: '1',
        diff: '-0.000000000000000001',
      },
    ],
  });
  expect(items[1]).toMatchObject({ diffCount: 1, projectionDiffs: [] });
  expect(items[2]).toMatchObject({ diffCount: 0, projectionDiffs: [] });
});
