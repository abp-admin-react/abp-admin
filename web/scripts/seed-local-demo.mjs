import assert from 'node:assert/strict';
import { chromium, request } from 'playwright';
import { adminOrigin, loginAsAdmin, submitAbpLogin } from './abp-login.mjs';

const memberOrigin = new URL(
  process.env.MEMBER_TEST_ORIGIN ?? 'http://127.0.0.1:8010',
).origin;
const staffPassword = process.env.IDENTITY_UI_DEMO_PASSWORD;
const memberPassword = process.env.MEMBER_UI_DEMO_PASSWORD;
const catalogOnly = process.argv.includes('--catalog-only');
assert.equal(
  process.env.SEED_IDENTITY_UI_DEMO,
  'true',
  'Enable SEED_IDENTITY_UI_DEMO for a local demo first',
);
assert.ok(
  process.env.ROLE_TEST_ADMIN_PASSWORD || process.env.IDENTITY_ADMIN_PASSWORD,
  'Missing local administrator password',
);
for (const origin of [adminOrigin, memberOrigin]) {
  assert.ok(
    ['localhost', '127.0.0.1', '[::1]'].includes(new URL(origin).hostname),
    'Only loopback deployments are supported',
  );
}
if (!catalogOnly) {
  assert.ok(
    staffPassword?.length >= 12 &&
      memberPassword?.length >= 12 &&
      staffPassword !== memberPassword,
    'Configure different local passwords of at least 12 characters for employees and members',
  );
}

const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL ?? 'chrome',
});
let api;
async function send(client, method, url, data, headers) {
  const response = await client.fetch(url, {
    method,
    data,
    headers,
    maxRedirects: 0,
  });
  assert.ok(
    response.ok(),
    `${method} ${url.split('?')[0]} returned HTTP ${response.status()}`,
  );
  if (response.headers()['content-type']?.includes('json'))
    return response.json();
}

async function catalog() {
  const displayName = '示例·标准版';
  const name = '示例·团队协作';
  const editions = await send(api, 'GET', '/api/app/edition/lookup');
  const edition =
    editions.items.find((e) => e.displayName === displayName) ??
    (await send(api, 'POST', '/api/app/edition', { displayName }));
  const base = '/api/app/tenant-package';
  const packages = await send(
    api,
    'GET',
    `${base}?Filter=${encodeURIComponent(name)}`,
  );
  let plan = packages.items.find((p) => p.name === name);
  if (!plan) {
    plan = await send(api, 'POST', base, {
      name,
      remark:
        '工作台、员工、部门、角色、会话与安全日志。业务权限在角色中单独分配。',
    });
    const endpoint = `${base}/${plan.id}/menu-selection`;
    const { tree } = await send(api, 'GET', endpoint);
    const pages = new Set([
      '/welcome',
      ...[
        'users',
        'organization-units',
        'roles',
        'sessions',
        'security-logs',
      ].map((item) => `/administration/identity/${item}`),
    ]);
    function pageIds(nodes) {
      return nodes.flatMap((node) =>
        pages.has(node.path) ? [node.id] : pageIds(node.children),
      );
    }
    const menuIds = pageIds(tree);
    assert.equal(
      menuIds.length,
      pages.size,
      'Missing demo routes in the host template',
    );
    await send(api, 'PUT', endpoint, { menuIds });
  }
  assert.ok(
    (await send(api, 'GET', `${base}/${plan.id}/menu-selection`)).checkedMenuIds
      .length,
    'The existing demo package is empty. Check its selection before provisioning.',
  );
  console.log('Ready: sample edition and team menu package');
  return { editionId: edition.id, packageId: plan.id };
}

async function createEmployee(name, permission, nickname, email) {
  const roles = '/api/identity/roles';
  const matches = await send(
    api,
    'GET',
    `${roles}?Filter=${encodeURIComponent(name)}`,
  );
  let role = matches.items.find((r) => r.name === name);
  if (!role) {
    role = await send(api, 'POST', roles, {
      name,
      isDefault: false,
      isPublic: false,
    });
    await send(api, 'PUT', `${roles}/${role.id}/permissions`, {
      expectedRoleName: name,
      expectedIsDefault: false,
      expectedPermissions: [{ name: permission, isGranted: false }],
      permissions: [{ name: permission, isGranted: true }],
    });
  }
  const grants = await send(
    api,
    'GET',
    `${roles}/${role.id}/permissions?expectedRoleName=${encodeURIComponent(name)}`,
  );
  assert.deepEqual(
    grants.groups
      .flatMap((g) => g.permissions)
      .filter((p) => p.isGranted)
      .map((p) => p.name),
    [permission],
    'Unexpected existing role permissions',
  );
  assert.ok(
    !role.isDefault && !role.isStatic,
    'A sample role cannot be the default or a built-in role',
  );
  const users = await send(
    api,
    'GET',
    `/api/identity/users?Filter=${encodeURIComponent(email)}`,
  );
  const existing = users.items.find((u) => u.email === email);
  if (existing) {
    assert.equal(
      existing.nickname ?? existing.extraProperties?.Nickname,
      nickname,
      'Unexpected existing employee',
    );
    const roles = await send(
      api,
      'GET',
      `/api/app/identity-user-admin/${existing.id}/direct-role-names`,
    );
    assert.deepEqual(roles.items, [name], 'Unexpected existing employee roles');
    return existing;
  }
  return send(api, 'POST', '/api/identity/users/by-nickname', {
    nickname,
    email,
    password: staffPassword,
    roleNames: [name],
    isActive: true,
    lockoutEnabled: true,
  });
}

async function prepareMember(email, nickname, employee) {
  const site = await request.newContext({ baseURL: memberOrigin });
  try {
    const session = () => send(site, 'GET', '/api/member/session');
    const headers = async () => ({
      'X-Member-CSRF': (await session()).csrfToken,
    });
    const signup = await site.post('/api/member/register', {
      headers: await headers(),
      data: { nickname, email, password: memberPassword },
    });
    assert.ok(
      [201, 409].includes(signup.status()),
      `Member registration returned HTTP ${signup.status()}`,
    );
    await send(
      site,
      'POST',
      '/api/member/login',
      { email, password: memberPassword },
      await headers(),
    );
    const member = (await session()).member;
    assert.ok(
      member.nickname === nickname && member.email === email,
      'Unexpected existing member',
    );
    if (employee) {
      const page = await browser.newPage({ locale: 'zh-CN' });
      await page.goto(`${adminOrigin}/user/login`);
      const token = await submitAbpLogin(
        page,
        adminOrigin,
        email,
        staffPassword,
      );
      const mine = await request.newContext({
        baseURL: adminOrigin,
        extraHTTPHeaders: { Authorization: `Bearer ${token}` },
      });
      try {
        const config = await send(
          mine,
          'GET',
          '/api/abp/application-configuration',
        );
        assert.equal(config.currentUser.id, employee.id);
        const path = '/api/app/my-membership';
        const link = await send(mine, 'GET', path);
        if (!link.memberId) {
          const { code } = await send(
            site,
            'POST',
            '/api/member/link-code',
            { password: memberPassword },
            await headers(),
          );
          assert.ok(typeof code === 'string' && code.length === 32);
          await page.goto(`${adminOrigin}/account/center`);
          await page.getByRole('tab', { name: '账号关联' }).click();
          await page.getByRole('tab', { name: '关联本人会员' }).click();
          await page.getByLabel('一次性关联码').fill(code);
          await page.getByRole('button', { name: '确认关联本人会员' }).click();
          await page.getByText('已关联本人会员账号').waitFor();
        }
        assert.equal(
          (await send(mine, 'GET', path)).memberId,
          member.id,
          'A different account is already linked',
        );
      } finally {
        await mine.dispose();
        await page.close();
      }
    }
    await send(site, 'POST', '/api/member/logout', {}, await headers());
  } finally {
    await site.dispose();
  }
}

try {
  api = await loginAsAdmin(await browser.newPage({ locale: 'zh-CN' }));
  const options = await catalog();
  if (!catalogOnly) {
    const tenants = await send(
      api,
      'GET',
      '/api/multi-tenancy/tenants?Filter=shop',
    );
    if (!tenants.items.some((t) => t.name === 'shop')) {
      await send(api, 'POST', '/api/app/tenant/with-options', {
        name: 'shop',
        adminEmailAddress: 'admin@shop.example.test',
        adminPassword: staffPassword,
        ...options,
      });
    }
    console.log('Ready: shop tenant');
    const email = 'finance@example.test';
    const finance = await createEmployee(
      '财务只读',
      'Finance.Voucher.View',
      '财务小林',
      email,
    );
    await createEmployee(
      '会员查询',
      'AbpAdmin.Members',
      '运营小周',
      'support@example.test',
    );
    console.log('Ready: finance reader and member support');
    await prepareMember(email, '会员小林', finance);
    await prepareMember('customer@example.test', '普通会员小叶');
    console.log('Ready: linked and independent members');
  }
} finally {
  await api?.dispose();
  await browser.close();
}
