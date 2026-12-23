import { beforeEach, describe, expect, it, vi } from 'vitest';

const request = vi.fn();
vi.mock('@umijs/max', () => ({ request: (...a: unknown[]) => request(...a) }));

import {
  ackHotWalletTxn,
  approveWithdraw,
  backfillOpening,
  completeWithdraw,
  getHotWalletTxns,
  refundWithdraw,
  rejectWithdraw,
  retryWithdraw,
  setWithdrawEnabled,
  setWithdrawHalt,
  setWithdrawVault,
  WD_STATUS_LABELS,
} from './withdrawal';

describe('withdrawal write requests skip global error handler', () => {
  beforeEach(() => {
    request.mockReset().mockResolvedValue(undefined);
  });

  const cases: Array<[string, () => Promise<unknown>]> = [
    ['approveWithdraw', () => approveWithdraw('w1')],
    ['rejectWithdraw', () => rejectWithdraw('w1', '风险拒绝')],
    ['refundWithdraw', () => refundWithdraw('w1', '链上未付出')],
    ['retryWithdraw', () => retryWithdraw('w1')],
    ['completeWithdraw', () => completeWithdraw('w1', `0x${'ab'.repeat(32)}`)],
    [
      'setWithdrawVault',
      () => setWithdrawVault(`0x${'1'.repeat(40)}`, `0x${'2'.repeat(32)}`),
    ],
    ['backfillOpening', () => backfillOpening()],
    ['ackHotWalletTxn', () => ackHotWalletTxn('t1', '运营手动转出')],
    ['setWithdrawEnabled', () => setWithdrawEnabled(true)],
    ['setWithdrawHalt', () => setWithdrawHalt(true)],
  ];

  it.each(cases)('%s 携带 skipErrorHandler', async (_name, call) => {
    await call();
    expect(request).toHaveBeenCalledExactlyOnceWith(
      expect.any(String),
      expect.objectContaining({ skipErrorHandler: true }),
    );
  });

  it('retryWithdraw / completeWithdraw 使用路径段 URL', async () => {
    request.mockClear();
    await retryWithdraw('w1');
    expect(request.mock.calls[0][0]).toBe(
      '/api/app/collection-withdraw-admin/w1/retry',
    );

    request.mockClear();
    await completeWithdraw('w1', `0x${'ab'.repeat(32)}`);
    expect(request.mock.calls[0][0]).toBe(
      '/api/app/collection-withdraw-admin/w1/complete?txHash=' +
        encodeURIComponent(`0x${'ab'.repeat(32)}`),
    );
  });

  it('ackHotWalletTxn 路径段 / getHotWalletTxns query 形态', async () => {
    request.mockClear();
    await ackHotWalletTxn('t1', '运营手动转出');
    expect(request.mock.calls[0][0]).toBe(
      '/api/app/collection-withdraw-admin/t1/ack-hot-wallet-txn',
    );
    expect(request.mock.calls[0][1]).toMatchObject({
      method: 'POST',
      params: { note: '运营手动转出' },
    });

    request.mockClear();
    request.mockResolvedValue({ totalCount: 0, items: [] });
    await getHotWalletTxns({ status: 'Anomaly', direction: 'Out' });
    expect(request.mock.calls[0][0]).toBe(
      '/api/app/collection-withdraw-admin/hot-wallet-txns',
    );
    expect(request.mock.calls[0][1]).toMatchObject({
      params: { status: 'Anomaly', direction: 'Out' },
    });
  });
});

describe('setWithdrawVault sends credentials in body only', () => {
  beforeEach(() => {
    request.mockReset().mockResolvedValue(undefined);
  });

  it('私钥出现在 data 而非 params/url', async () => {
    await setWithdrawVault(`0x${'1'.repeat(40)}`, `0x${'2'.repeat(32)}`);
    const [url, options] = request.mock.calls[0] as [
      string,
      { data?: unknown; params?: unknown },
    ];
    expect(url).not.toContain('privateKey');
    expect(JSON.stringify(options.params ?? {})).not.toContain('privateKey');
    expect(options.data).toMatchObject({ privateKey: `0x${'2'.repeat(32)}` });
  });
});

describe('WD_STATUS_LABELS covers all withdraw statuses', () => {
  it('七个状态齐全', () => {
    expect(Object.keys(WD_STATUS_LABELS).sort()).toEqual(
      [
        'BroadcastFailed',
        'Broadcasting',
        'Cancelled',
        'Completed',
        'Pending',
        'Processing',
        'Rejected',
      ].sort(),
    );
  });
});
