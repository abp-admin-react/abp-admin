import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  deleteAdjust,
  getAdjust,
  getAdjustmentClient,
  getVoucher,
  reopenAdjust,
  reverseAdjust,
  submitAdjust,
  updateAdjust,
} from './finance';
import { STORAGE_KEYS } from './storageKeys';

const { request } = vi.hoisted(() => ({ request: vi.fn() }));
vi.mock('@umijs/max', () => ({ request }));

const draft = {
  amount: 12,
  currency: 'CNY',
  debitAccountCode: '1002',
  reason: '纠正差额',
};

function session(user: string, ...permissions: string[]) {
  return {
    currentUser: { userid: user, name: `审核员 ${user}` },
    grantedPolicies: Object.fromEntries(
      permissions.map((key) => [`Finance.Adjust.${key}`, true]),
    ),
  };
}

afterEach(() => {
  localStorage.clear();
  request.mockReset();
});

describe('演示账簿调账使用会话身份和授权', () => {
  beforeEach(() => localStorage.setItem(STORAGE_KEYS.financeUseMock, '1'));

  it('仅有演示壳不能创建调账单', async () => {
    localStorage.setItem(STORAGE_KEYS.financeShellAccess, '1');
    await expect(
      getAdjustmentClient(session('owner')).create(draft),
    ).rejects.toMatchObject({
      response: { status: 403 },
      info: { code: 'Finance:Adjust:CreateDenied' },
    });
  });

  async function createPending() {
    const created = await getAdjustmentClient(
      session('owner', 'Create'),
    ).create(draft);
    expect(created).toMatchObject({
      applicantId: 'owner',
      applicantName: '审核员 owner',
    });
    await submitAdjust(created.id);
    return created.id;
  }

  describe.each(['Approve', 'Reject'] as const)('%s', (action) => {
    async function review(user: string, permissions: string[], id: string) {
      const client = getAdjustmentClient(session(user, ...permissions));
      return action === 'Approve'
        ? client.approve(id)
        : client.reject(id, ' 账目待核实 ');
    }

    it.each([
      ['owner', [action, 'ApproveOwn']],
      ['other', [action]],
    ] as const)(
      '允许 %s 审核并记录操作者，重复操作不改动单据',
      async (user, granted) => {
        const id = await createPending();
        const reviewed = await review(user, [...granted], id);
        expect(reviewed).toMatchObject({
          auditorId: user,
          auditorName: `审核员 ${user}`,
          status: action === 'Approve' ? 'Posted' : 'Rejected',
        });
        if (action === 'Approve') {
          if (!reviewed.voucherId) throw new Error('已过账审批缺少凭证 ID');
          expect(await getVoucher(reviewed.voucherId)).toMatchObject({
            bizRefId: id,
            creatorName: `审核员 ${user}`,
          });
        } else {
          expect(reviewed.rejectReason).toBe('账目待核实');
        }
        await expect(review(user, [...granted], id)).rejects.toMatchObject({
          response: { status: 400 },
          info: { code: 'Finance:Adjust:InvalidStatus' },
        });
        expect(await getAdjust(id)).toEqual(reviewed);
        expect(request).not.toHaveBeenCalled();
      },
    );

    it('本人缺自审权，开菜单演示权限也无法代替', async () => {
      localStorage.setItem(STORAGE_KEYS.financeShellAccess, '1');
      const id = await createPending();
      await expect(review('owner', [action], id)).rejects.toMatchObject({
        response: { status: 403 },
        info: { code: 'Client:Forbidden' },
      });
      expect(await getAdjust(id)).toMatchObject({ status: 'Pending' });
    });

    it('自审权和另一项操作权均不能代替当前操作权', async () => {
      localStorage.setItem(STORAGE_KEYS.financeShellAccess, '1');
      const id = await createPending();
      await expect(
        review(
          'owner',
          ['ApproveOwn', action === 'Approve' ? 'Reject' : 'Approve'],
          id,
        ),
      ).rejects.toMatchObject({
        response: { status: 403 },
        info: { code: `Finance:Adjust:${action}Denied` },
      });
      expect((await getAdjust(id)).status).toBe('Pending');
    });
  });

  it('拒绝原因在权限和单据状态之前校验', async () => {
    await expect(
      getAdjustmentClient(session('other')).reject('missing', ' '),
    ).rejects.toMatchObject({
      response: { status: 400 },
      info: { code: 'Finance:Adjust:RejectReasonRequired' },
    });
  });

  it.each([
    ['修改', (id: string) => updateAdjust(id, { amount: 99 })],
    ['删除', deleteAdjust],
    ['重复提交', submitAdjust],
    ['红冲', reverseAdjust],
    [
      '重新编辑',
      (id: string) => reopenAdjust(id, { id: 'owner', canCreate: true }),
    ],
  ] as const)('待审核单据禁止%s，原状态及金额保持不变', async (_, action) => {
    const id = await createPending();
    await expect(action(id)).rejects.toMatchObject({
      response: { status: 400 },
      info: { code: 'Finance:Adjust:InvalidStatus' },
    });
    expect(await getAdjust(id)).toMatchObject({
      status: 'Pending',
      amount: 12,
    });
  });

  it('驳回后只允许仍有创建权的原制单人重开，重新提交保留驳回意见', async () => {
    const id = await createPending();
    await getAdjustmentClient(session('reviewer', 'Reject')).reject(
      id,
      '补附件',
    );
    await expect(
      reopenAdjust(id, { id: 'owner', canCreate: false }),
    ).rejects.toMatchObject({
      response: { status: 403 },
      info: { code: 'Finance:Adjust:CreateDenied' },
    });
    await expect(
      reopenAdjust(id, { id: 'other', canCreate: true }),
    ).rejects.toMatchObject({
      response: { status: 403 },
      info: { code: 'Finance:Adjust:ReopenDenied' },
    });
    expect(
      await reopenAdjust(id, { id: 'owner', canCreate: true }),
    ).toMatchObject({ status: 'Draft' });
    expect(await submitAdjust(id)).toMatchObject({
      status: 'Pending',
      rejectReason: '补附件',
    });
  });

  it('已过账单据仅能红冲一次', async () => {
    const id = await createPending();
    await getAdjustmentClient(session('reviewer', 'Approve')).approve(id);
    expect(await reverseAdjust(id)).toMatchObject({ status: 'Reversed' });
    await expect(reverseAdjust(id)).rejects.toMatchObject({
      info: { code: 'Finance:Adjust:InvalidStatus' },
    });
  });
});

describe('真实账簿调账由服务端识别操作者', () => {
  it('建单、通过、驳回请求仅传业务字段，权限由接口判定', async () => {
    const client = getAdjustmentClient(session('owner'));
    request.mockResolvedValue({ id: 'adjustment', status: 0 });
    await client.create(draft);
    await client.approve('adjustment');
    await client.reject('adjustment', '核对');
    expect(request.mock.calls[0][1].data).not.toHaveProperty('applicantId');
    expect(request.mock.calls[0][1].data).not.toHaveProperty('applicantName');
    expect(request).toHaveBeenNthCalledWith(
      2,
      '/api/app/fin-manual-adjust/adjustment/approve',
      {
        method: 'POST',
        data: undefined,
        skipErrorHandler: true,
      },
    );
    expect(request).toHaveBeenNthCalledWith(
      3,
      '/api/app/fin-manual-adjust/adjustment/reject',
      {
        method: 'POST',
        data: { rejectReason: '核对' },
        skipErrorHandler: true,
      },
    );
    const forbidden = {
      response: { status: 403, data: { error: { code: 'Client:Forbidden' } } },
    };
    request.mockRejectedValue(forbidden);
    await expect(
      getAdjustmentClient(session('owner', 'Approve', 'ApproveOwn')).approve(
        'adjustment',
      ),
    ).rejects.toBe(forbidden);
  });
});
