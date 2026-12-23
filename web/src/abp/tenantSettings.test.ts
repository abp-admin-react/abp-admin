import { beforeEach, describe, expect, it, vi } from 'vitest';
import { deleteFeatures, getFeatures, updateFeatures } from './features';
import { applyTenantPackage, previewTenantPackage } from './tenantPackages';
import { updateTenantConnectionStrings } from './tenants';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));

beforeEach(() => {
  request.mockReset();
});

describe('功能配置的宿主与租户隔离', () => {
  it.each([
    ['T', undefined, { providerName: 'T' }],
    ['T', 'tenant-1', { providerName: 'T', providerKey: 'tenant-1' }],
    ['E', 'edition-2', { providerName: 'E', providerKey: 'edition-2' }],
  ] as const)(
    '读写和恢复默认使用相同目标 %s / %s',
    async (name, key, params) => {
      const features = [{ name: 'Storage.Quota', value: '0' }];
      await getFeatures(name, key);
      await updateFeatures(name, key, features);
      await deleteFeatures(name, key);
      const endpoint = '/api/feature-management/features';
      expect(request.mock.calls).toStrictEqual([
        [endpoint, { method: 'GET', params }],
        [endpoint, { method: 'PUT', params, data: { features } }],
        [endpoint, { method: 'DELETE', params }],
      ]);
    },
  );
});

describe('租户套餐变更', () => {
  it.each([null, 'basic'])(
    '预览和应用套餐 %s 都绑定宿主操作者和目标租户',
    async (packageId) => {
      const signal = new AbortController().signal;
      request.mockResolvedValueOnce({
        added: ['orders'],
        removed: [],
        previewStamp: 'stamp-1',
      });
      const { previewStamp } = await previewTenantPackage(
        'target',
        packageId,
        'actor',
        signal,
      );
      await applyTenantPackage('target', packageId, previewStamp, 'actor');
      const options = {
        method: 'POST',
        expectedUserId: 'actor',
        expectedTenantId: null,
      };
      expect(request.mock.calls).toStrictEqual([
        [
          '/api/app/tenant/target/package-preview',
          { ...options, signal, data: { packageId } },
        ],
        [
          '/api/app/tenant/target/apply-package',
          { ...options, data: { packageId, previewStamp: 'stamp-1' } },
        ],
      ]);
    },
  );

  it('过期预览交给调用方处理，不静默重试', async () => {
    const conflict = { response: { status: 409 } };
    request.mockRejectedValue(conflict);
    await expect(
      applyTenantPackage('target', 'basic', 'old', 'actor'),
    ).rejects.toBe(conflict);
    expect(request).toHaveBeenCalledOnce();
  });
});

describe('租户数据库全量更新', () => {
  it.each([
    { useSharedDatabase: true, items: [] },
    {
      useSharedDatabase: false,
      items: [{ name: 'Default' }, { name: 'Audit', value: '' }],
    },
    { useSharedDatabase: false, items: [{ name: 'Default', value: '****' }] },
  ])('保留共享状态和连接串留空方式 %#', async (data) => {
    const expected = structuredClone(data);
    await updateTenantConnectionStrings('target', data);
    expect(request.mock.calls).toStrictEqual([
      [
        '/api/app/tenant/target/connection-strings',
        { method: 'PUT', data: expected },
      ],
    ]);
  });
});
