import { afterEach, describe, expect, it, vi } from 'vitest';
import { syncTenantFromSubdomain } from './subdomain';
import { getAbpHeaders, getStoredTenant, setStoredTenant } from './tenant';

vi.mock('@umijs/max', () => ({ request: vi.fn() }));

function mockHost(hostname: string) {
  vi.spyOn(window.location, 'hostname', 'get').mockReturnValue(hostname);
  const fetch = vi.fn();
  vi.stubGlobal('fetch', fetch);
  return fetch;
}

describe('子域名租户同步', () => {
  afterEach(() => {
    setStoredTenant(null);
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it.each(['localhost', '127.0.0.1', 'www.localhost', 'demo.localhost.test'])(
    '%s 不查询租户',
    async (host) => {
      const fetch = mockHost(host);

      expect(await syncTenantFromSubdomain()).toEqual({ mode: 'host' });
      expect(fetch).not.toHaveBeenCalled();
    },
  );

  it.each([
    { success: false, tenantId: 'ignored', isActive: true },
    { success: true, tenantId: 'disabled', isActive: false },
    { success: true, isActive: true },
  ])('子域名解析无效时清除旧租户，阻止宿主登录 (%j)', async (result) => {
    mockHost('demo.localhost').mockResolvedValue(Response.json(result));
    setStoredTenant({ id: 'stale', name: 'old' });

    expect(await syncTenantFromSubdomain()).toEqual({
      mode: 'missing',
      name: 'demo',
    });
    expect(getStoredTenant()).toBeNull();
    expect(getAbpHeaders()).not.toHaveProperty('__tenant');
  });

  it('查询失败后重试，只携带服务端核实的新租户 ID', async () => {
    const fetch = mockHost('Demo.localhost')
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce(
        Response.json({
          success: true,
          tenantId: 'new',
          name: 'Demo',
          isActive: true,
        }),
      );
    setStoredTenant({ id: 'stale', name: 'old' });

    expect(await syncTenantFromSubdomain()).toEqual({
      mode: 'missing',
      name: 'demo',
    });
    expect(getAbpHeaders()).not.toHaveProperty('__tenant');

    const tenant = { id: 'new', name: 'Demo' };
    expect(await syncTenantFromSubdomain()).toEqual({ mode: 'tenant', tenant });
    expect(fetch).toHaveBeenLastCalledWith(
      '/api/abp/multi-tenancy/tenants/by-name/demo',
      expect.objectContaining({ credentials: 'omit' }),
    );
    expect(getStoredTenant()).toEqual(tenant);
    expect(getAbpHeaders().__tenant).toBe('new');
  });
});
