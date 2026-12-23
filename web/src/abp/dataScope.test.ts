import { beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('@umijs/max', () => ({
  request: vi.fn(),
}));

import { request } from '@umijs/max';
import {
  DataScopePurpose,
  DataScopeType,
  saveRoleDataScope,
} from './dataScope';

const mockRequest = vi.mocked(request);

const calls = () =>
  mockRequest.mock.calls as unknown as Array<
    [string, Record<string, unknown>?]
  >;

const payload = {
  roleName: 'operator',
  scopeType: DataScopeType.CurrentOu,
};

function httpError(status: number) {
  return Object.assign(new Error(`HTTP ${status}`), {
    response: { status },
  });
}

describe('saveRoleDataScope 404 判别', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('读到 404（未配置过）→ 走创建', async () => {
    mockRequest.mockRejectedValueOnce(httpError(404));
    mockRequest.mockResolvedValueOnce({ id: 'new' });

    await saveRoleDataScope(payload);

    expect(mockRequest).toHaveBeenCalledTimes(2);
    expect(calls()[0][1]?.params).toEqual({ RoleName: 'operator' });
    expect(calls()[1][1]).toMatchObject({ method: 'POST' });
  });

  it.each([true, false])(
    '员工范围按同一用途读写，已有记录 %s',
    async (existing) => {
      const employee = { ...payload, purpose: DataScopePurpose.Employee };
      if (existing) mockRequest.mockResolvedValueOnce({ id: 'staff' });
      else mockRequest.mockRejectedValueOnce(httpError(404));
      mockRequest.mockResolvedValueOnce({ id: 'staff' });
      await saveRoleDataScope(employee);
      expect(calls()[0][1]?.params).toEqual({
        RoleName: 'operator',
        Purpose: 1,
      });
      expect(calls()[1]).toEqual([
        existing
          ? '/api/app/role-data-scope/staff'
          : '/api/app/role-data-scope',
        { method: existing ? 'PUT' : 'POST', data: { ...payload, purpose: 1 } },
      ]);
    },
  );

  it('读到已有记录 → 走更新', async () => {
    mockRequest.mockResolvedValueOnce({ id: 'existing-1' });
    mockRequest.mockResolvedValueOnce({ id: 'existing-1' });

    await saveRoleDataScope(payload);

    expect(mockRequest).toHaveBeenCalledTimes(2);
    expect(calls()[1][0]).toContain('/role-data-scope/existing-1');
    expect(calls()[1][1]).toMatchObject({ method: 'PUT' });
  });

  it.each([403, 500])(
    '读到 %d（读失败，不是不存在）→ 上抛而不是误创建',
    async (status) => {
      mockRequest.mockRejectedValueOnce(httpError(status));

      await expect(saveRoleDataScope(payload)).rejects.toThrow();

      expect(mockRequest).toHaveBeenCalledTimes(1);
      expect(calls()[0][1]).toMatchObject({ method: 'GET' });
    },
  );

  it('读到无 response 形态的错误（网络层）→ 上抛', async () => {
    mockRequest.mockRejectedValueOnce(new Error('Network Error'));

    await expect(saveRoleDataScope(payload)).rejects.toThrow();
    expect(mockRequest).toHaveBeenCalledTimes(1);
  });
});
