import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';
import { submitAbpLogin } from './abp-login.mjs';
import { checkDuplicateUserForm } from './check-duplicate-user-form.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const outDir =
  process.env.ROLE_TEST_OUTPUT ?? path.join(__dirname, '..', 'e2e-output');
fs.mkdirSync(outDir, { recursive: true });

const FRONT = new URL(process.env.ROLE_TEST_ORIGIN ?? 'http://localhost:8000')
  .origin;
const ADMIN_USER = process.env.ROLE_TEST_ADMIN_USER ?? 'superadmin';
const ADMIN_PASS =
  process.env.ROLE_TEST_ADMIN_PASSWORD ?? process.env.IDENTITY_ADMIN_PASSWORD;
assert.ok(ADMIN_PASS, 'Set ROLE_TEST_ADMIN_PASSWORD for the isolated database');
const stamp = randomUUID().slice(0, 8);
const fixturePassword = `Qa9!${randomUUID()}`;
const nickname = `e2euser${stamp}`;
const sharedEmail = `${nickname}@example.test`;
const createUserEndpoint = '/api/identity/users/by-nickname';
const roleName = `e2erole${stamp}`;
const tenantName = `phase2${stamp}`;

function tenantOrigin(name) {
  const origin = new URL(FRONT);
  origin.hostname = `${name}.localhost`;
  return origin.origin;
}

function shot(page, name) {
  return page.screenshot({
    path: path.join(outDir, `${name}.png`),
    fullPage: true,
  });
}

async function loginViaAbp(page, entry, expectedOrigin, name, password) {
  await page.goto(entry);
  const entryUrl = new URL(entry);
  const tenantSubdomain = entryUrl.hostname.endsWith('.localhost');
  if (tenantSubdomain) {
    await page.getByTestId('abp-login').click();
  }
  const tenantLabel =
    entryUrl.searchParams.get('tenant') ??
    (tenantSubdomain ? entryUrl.hostname.split('.')[0] : null);
  await page
    .locator('.card-body p.text-muted')
    .filter({ hasText: tenantLabel ?? /宿主|Host/i })
    .waitFor({ timeout: 60000 });
  if (tenantLabel && name.includes('@')) {
    const related = await page.context().newPage();
    try {
      const links = ['ForgotPassword'];
      if (await page.locator('a[href*="/Account/Register"]').count())
        links.push('Register');
      const organization = related
        .locator('.card-body p.text-muted')
        .filter({ hasText: tenantLabel });
      for (const destination of links) {
        const href = await page
          .locator(`a[href*="/Account/${destination}"]`)
          .getAttribute('href');
        assert.ok(href);
        await related.goto(new URL(href, page.url()).href);
        await organization.waitFor();
        await related.locator('.card-body a[href*="/Account/Login"]').click();
        await organization.waitFor();
      }
    } finally {
      await related.close();
    }
  }
  return submitAbpLogin(page, expectedOrigin, name, password);
}

async function createViaForm(page, label, endpoint, values) {
  await page.getByRole('button', { name: label }).click();
  const form = page.getByRole('dialog', { name: label, exact: true });
  for (const [field, value] of Object.entries(values)) {
    await form.getByLabel(field, { exact: true }).fill(value);
  }
  const [created] = await Promise.all([
    page.waitForResponse(
      (r) =>
        new URL(r.url()).pathname === endpoint &&
        r.request().method() === 'POST',
      { timeout: 180000 },
    ),
    form.locator('.ant-modal-footer .ant-btn-primary').click(),
  ]);
  assert.ok(created.ok(), `${label} returned HTTP ${created.status()}`);
  return created.json();
}

async function verifyEmailLogin(
  browser,
  entry,
  origin,
  email,
  password,
  user,
  tenantId,
) {
  const context = await browser.newContext({
    ignoreHTTPSErrors: true,
    locale: 'zh-CN',
  });
  try {
    const page = await context.newPage();
    const token = await loginViaAbp(page, entry, origin, email, password);
    const headers = {
      Authorization: `Bearer ${token}`,
      ...(tenantId && { __tenant: tenantId }),
    };
    const get = async (url) =>
      page.evaluate(
        async ({ url, headers }) => {
          const response = await fetch(url, { headers });
          if (response.status !== 200)
            throw new Error(`${url} returned ${response.status}`);
          return response.json();
        },
        { url, headers },
      );
    const { currentUser } = await get('/api/abp/application-configuration');
    assert.equal(currentUser.id, user.id);
    assert.equal(currentUser.tenantId ?? null, tenantId);
    const options = await get('/api/app/account-passkey/creation-options');
    const passkeyUser = JSON.parse(options.json).user;
    assert.equal(passkeyUser.name, email);
    assert.equal(passkeyUser.displayName, user.extraProperties.Nickname);
  } finally {
    await context.close();
  }
}

async function editRoleGrant(page, role, enabled) {
  const policy = 'AbpIdentity.Users';
  if (enabled) {
    await page.goto(`${FRONT}/administration/menus`);
    const search = page.getByLabel('搜索菜单', { exact: true });
    await search.fill(policy);
    await search.press('Enter');
    const row = page.locator(`tr[data-row-key$=":${policy}"]`).first();
    await row.waitFor();
    await shot(page, '04a-menu-buttons');
    await row.getByRole('button', { name: /设置角色授权/ }).click();
    await page.waitForURL(/identity\/roles\?menuId=/);
  }
  const endpoint = `/api/identity/roles/${role.id}/permissions`;
  const response = (method) =>
    page.waitForResponse(
      (r) =>
        new URL(r.url()).pathname === endpoint &&
        r.request().method() === method,
    );
  const grant = (data) =>
    data.groups
      .flatMap((group) => group.permissions)
      .find((row) => row.name === policy);
  const filter = page.getByLabel('搜索角色', { exact: true });
  await filter.fill(role.name);
  await filter.press('Enter');
  const trigger = page.locator(`[id="role-permissions-${role.id}"]`);
  await trigger.waitFor();
  const [initial] = await Promise.all([response('GET'), trigger.click()]);
  assert.ok(initial.ok());
  const snapshot = await initial.json();
  assert.equal(grant(snapshot)?.isGranted, !enabled);
  const dialog = page
    .getByRole('dialog')
    .filter({ hasText: `菜单权限 · ${role.name}` });
  if (!enabled) {
    await dialog.getByLabel('搜索权限', { exact: true }).fill(policy);
    assert.equal(
      await dialog.getByRole('checkbox', { name: '全选菜单权限' }).count(),
      0,
    );
  }
  const checkbox = dialog.locator(`section input[name="${policy}"]`);
  await checkbox.waitFor();
  assert.equal(await checkbox.count(), 1);
  if (enabled) await shot(page, '04a-role-tree');
  await checkbox.setChecked(enabled);
  await dialog.getByText('本次改动', { exact: true }).click();
  assert.equal(await checkbox.isChecked(), enabled);
  if (enabled) {
    await dialog
      .getByRole('button', { name: '保存变更', disabled: false })
      .waitFor();
    await shot(page, '04a-role-pending');
  }
  const reads = [];
  const recordRead = (res) => {
    if (
      new URL(res.url()).pathname === endpoint &&
      res.request().method() === 'GET'
    ) {
      reads.push(res);
    }
  };
  page.on('response', recordRead);
  try {
    const [saved] = await Promise.all([
      response('PUT'),
      dialog.getByRole('button', { name: '保存变更' }).click(),
    ]);
    assert.equal(saved.status(), 204);
    assert.deepEqual(saved.request().postDataJSON(), {
      expectedRoleName: role.name,
      expectedIsDefault: false,
      expectedPermissions: [{ name: policy, isGranted: !enabled }],
      permissions: [{ name: policy, isGranted: enabled }],
    });
    await dialog.waitFor({ state: 'hidden' });
    const observed = await Promise.all(
      reads.map(async (res) => {
        assert.equal(res.status(), 200);
        return grant(await res.json())?.isGranted;
      }),
    );
    assert.deepEqual(observed, [!enabled, enabled]);
  } finally {
    page.off('response', recordRead);
  }
}

async function verifyRoleGrant(browser, admin, adminToken, role, user) {
  const xsrf = (await admin.context().cookies(FRONT)).find(
    (cookie) => cookie.name === 'XSRF-TOKEN',
  );
  const assign = async (roleNames) => {
    const saved = await admin.request.put(
      `${FRONT}/api/identity/users/${user.id}/roles`,
      {
        headers: {
          Authorization: `Bearer ${adminToken}`,
          ...(xsrf && {
            RequestVerificationToken: decodeURIComponent(xsrf.value),
          }),
        },
        data: { roleNames },
      },
    );
    assert.equal(saved.status(), 204, 'assign temporary role');
  };
  const member = await browser.newContext({
    ignoreHTTPSErrors: true,
    locale: 'zh-CN',
  });
  await assign([role.name]);
  try {
    const page = await member.newPage();
    const token = await loginViaAbp(
      page,
      `${FRONT}/user/login`,
      FRONT,
      sharedEmail,
      fixturePassword,
    );
    const check = async (allowed) => {
      const denied = page.getByText('你没有访问此页面的权限', { exact: true });
      const users = page.getByLabel('搜索员工');
      await (allowed ? users : denied).waitFor({ timeout: 45000 });
      assert.equal(await (allowed ? denied : users).count(), 0);
      const headers = { Authorization: `Bearer ${token}` };
      const response = await member.request.get(
        `${FRONT}/api/identity/users?MaxResultCount=1`,
        { headers },
      );
      assert.equal(response.status(), allowed ? 200 : 403);
      const menu = await member.request.get(`${FRONT}/api/app/my-menu`, {
        headers,
      });
      assert.equal(menu.status(), 200);
      const hasUsers = (items) =>
        items.some(
          (item) =>
            item.path?.endsWith('/identity/users') ||
            hasUsers(item.children ?? []),
        );
      assert.equal(hasUsers((await menu.json()).items), allowed);
    };
    await page.goto(`${FRONT}/administration/identity/users`);
    await check(false);
    await editRoleGrant(admin, role, true);
    await check(true);
    await shot(page, '04b-member-granted');
    await editRoleGrant(admin, role, false);
    await check(false);
    await shot(page, '04c-member-revoked');
  } finally {
    await member.close();
    await assign([]);
  }
}

async function verifyPublicRegistration(browser, admin, adminToken, fixtures) {
  const email = `registration-${stamp}@example.test`;
  const context = await browser.newContext({ locale: 'zh-CN' });
  const lookup = async () => {
    const response = await admin.request.get(`${FRONT}/api/identity/users`, {
      headers: { Authorization: `Bearer ${adminToken}` },
      params: { Filter: email, MaxResultCount: 10 },
    });
    assert.equal(response.status(), 200);
    return (await response.json()).items.filter((row) => row.email === email);
  };
  try {
    const page = await context.newPage();
    await page.goto(`${FRONT}/Account/ForgotPassword`);
    await page
      .locator('.card-body p')
      .filter({ hasText: /宿主|Host/i })
      .waitFor();
    const registerPage = `${FRONT}/Account/Register`;
    const disabled = await context.request.get(registerPage, {
      maxRedirects: 0,
    });
    assert.equal(disabled.status(), 404);
    const form = await context.request.post(registerPage, {
      form: {},
      maxRedirects: 0,
    });
    assert.ok(
      [400, 403, 404].includes(form.status()),
      `Unexpected register form response ${form.status()}`,
    );
    const rejected = await context.request.post(
      `${FRONT}/api/account/register`,
      {
        maxRedirects: 0,
        data: {
          userName: email,
          emailAddress: email,
          password: fixturePassword,
          appName: 'MVC',
          extraProperties: { Nickname: nickname },
        },
      },
    );
    assert.ok(
      [400, 401, 403, 404].includes(rejected.status()),
      `Unexpected registration response ${rejected.status()}`,
    );
    assert.equal((await lookup()).length, 0);
  } finally {
    for (const row of await lookup())
      fixtures.push(`/api/identity/users/${row.id}`);
    await context.close();
  }
}

async function main() {
  const browser = await chromium.launch({
    channel: process.env.PLAYWRIGHT_CHANNEL ?? 'chrome',
    headless: true,
    args: ['--ignore-certificate-errors'],
  });
  const context = await browser.newContext({
    ignoreHTTPSErrors: true,
    locale: 'zh-CN',
    viewport: { width: 1440, height: 900 },
  });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  const errors = [];
  const fixtures = [];
  let token;
  page.on('pageerror', (err) => errors.push(String(err)));

  try {
    console.log('1) Failed callback, keyboard retry and host login');
    await page.goto(`${FRONT}/user/callback?error=access_denied`);
    await page.getByText('登录失败', { exact: true }).waitFor();
    const retry = page.getByRole('button', { name: '返回登录' });
    await retry.waitFor();
    await page.keyboard.press('Tab');
    assert.ok(
      await retry.evaluate((button) => button === document.activeElement),
    );
    await page.keyboard.press('Enter');
    await page.waitForURL((url) => url.pathname === '/Account/Login');
    await page
      .locator('.card-body p.text-muted')
      .filter({ hasText: /宿主|Host/i })
      .waitFor();
    token = await submitAbpLogin(page, FRONT, ADMIN_USER, ADMIN_PASS);
    await page.locator('.ant-pro-global-header').waitFor({ timeout: 30000 });
    await shot(page, '01-host-welcome');

    console.log('2) Users CRUD');
    await page.goto(`${FRONT}/identity/users`);
    await page
      .getByRole('button', { name: '新建员工' })
      .waitFor({ timeout: 30000 });
    await page.getByText(ADMIN_USER).first().waitFor({ timeout: 30000 });
    await shot(page, '02-users');
    const user = await createViaForm(page, '新建员工', createUserEndpoint, {
      昵称: nickname,
      邮箱: sharedEmail,
      密码: fixturePassword,
    });
    fixtures.push(`/api/identity/users/${user.id}`);
    assert.equal(user.extraProperties.Nickname, nickname);
    await page.getByText(nickname, { exact: true }).first().waitFor();
    await verifyEmailLogin(
      browser,
      `${FRONT}/user/login`,
      FRONT,
      sharedEmail,
      fixturePassword,
      user,
      null,
    );
    await shot(page, '03-user-created');

    console.log('2a) Duplicate identity fields and corrected resubmission');
    const duplicateChecks = await checkDuplicateUserForm(
      page,
      token,
      user,
      fixturePassword,
      fixtures,
      path.join(outDir, '03b-duplicate-fields.png'),
    );
    fs.writeFileSync(
      path.join(outDir, '03a-duplicate-users.json'),
      JSON.stringify(duplicateChecks, null, 2),
    );
    console.log('2b) Back-office public registration is closed');
    await verifyPublicRegistration(browser, page, token, fixtures);

    console.log('3) Roles CRUD');
    await page.goto(`${FRONT}/identity/roles`);
    await page
      .getByRole('button', { name: '新建角色' })
      .waitFor({ timeout: 30000 });
    const adminRow = page
      .getByRole('row')
      .filter({ hasText: '平台超级管理员' });
    await adminRow.getByRole('button', { name: '查看权限' }).click();
    const view = page
      .getByRole('dialog')
      .filter({ hasText: '内置管理员的权限由系统维护，仅供查看' });
    await view.getByPlaceholder('搜索菜单、权限名称或代码').waitFor();
    const branch = view
      .getByRole('checkbox', { name: /^选择.+下的权限$/ })
      .first();
    await branch.waitFor();
    assert.ok(await branch.isDisabled());
    assert.equal(await view.locator('input[type=checkbox]:enabled').count(), 0);
    assert.equal(
      await view.getByRole('button', { name: '保存变更' }).count(),
      0,
    );
    await shot(page, '03c-admin-permissions');
    await view
      .getByRole('button', { name: /^关\s*闭$/ })
      .last()
      .click();
    await view.waitFor({ state: 'hidden' });
    const role = await createViaForm(page, '新建角色', '/api/identity/roles', {
      名称: roleName,
    });
    fixtures.push(`/api/identity/roles/${role.id}`);
    await shot(page, '04-role-created');

    console.log('4) Role permissions');
    await verifyRoleGrant(browser, page, token, role, user);
    await shot(page, '05-role-permissions');

    console.log('5) Create an isolated tenant');
    await page.goto(`${FRONT}/tenants`);
    const tenant = await createViaForm(
      page,
      '新建租户',
      '/api/multi-tenancy/tenants',
      {
        租户名称: tenantName,
        管理员邮箱: `admin@${tenantName}.test`,
        管理员密码: fixturePassword,
      },
    );
    fixtures.push(`/api/multi-tenancy/tenants/${tenant.id}`);
    await shot(page, '06-tenants');

    console.log('6) Missing subdomain');
    const missing = await context.newPage();
    await missing.goto(`${tenantOrigin(`missing-${stamp}`)}/user/login`, {
      waitUntil: 'domcontentloaded',
      timeout: 60000,
    });
    await missing.getByText('租户不存在').waitFor({ timeout: 30000 });
    await shot(missing, '07-tenant-not-found');
    await missing.close();

    console.log('7) Tenant login and host/tenant isolation');
    const tenantContext = await browser.newContext({
      ignoreHTTPSErrors: true,
      locale: 'zh-CN',
      viewport: { width: 1440, height: 900 },
    });
    const tenantPage = await tenantContext.newPage();
    tenantPage.setDefaultTimeout(20000);
    try {
      const subdomain = tenantOrigin(tenantName);
      const useQuery = process.env.ROLE_TEST_TENANT_ENTRY === 'query';
      const tenantFront = useQuery ? FRONT : subdomain;
      if (useQuery) {
        await tenantPage.goto(`${subdomain}/user/login`);
        await tenantPage.getByTestId('abp-login').waitFor();
        await tenantPage
          .getByText(`当前上下文：${tenantName}（子域名）`, { exact: true })
          .waitFor();
      }
      const entry = useQuery
        ? `${FRONT}/user/login?tenant=${tenantName}`
        : `${subdomain}/user/login`;
      const tenantAdminToken = await loginViaAbp(
        tenantPage,
        entry,
        tenantFront,
        'admin',
        fixturePassword,
      );
      await shot(tenantPage, '08-tenant-welcome');
      await tenantPage
        .locator('.ant-tag')
        .filter({ hasText: tenantName })
        .waitFor({ timeout: 30000 });
      if (await tenantPage.getByRole('link', { name: '租户管理' }).count()) {
        throw new Error('Tenant admin should not see Host tenant management');
      }
      await tenantPage.goto(`${tenantFront}/identity/users`);
      await tenantPage
        .getByRole('button', { name: '新建员工' })
        .waitFor({ timeout: 30000 });
      const tenantSearch = tenantPage.getByLabel('搜索员工');
      await tenantSearch.fill(nickname);
      const [result] = await Promise.all([
        tenantPage.waitForResponse(
          (r) =>
            new URL(r.url()).pathname ===
              '/api/app/identity-user-search/query' &&
            r.request().postDataJSON()?.keyword === nickname,
        ),
        tenantSearch.press('Enter'),
      ]);
      assert.ok(result.ok());
      assert.equal((await result.json()).totalCount, 0);
      const hostUserVisible = await tenantPage
        .getByText(nickname, { exact: true })
        .count();
      if (hostUserVisible) {
        throw new Error('Host user leaked into tenant user list');
      }
      await shot(tenantPage, '09-tenant-users');
      const tenantPassword = `Qa9!${randomUUID()}`;
      const tenantUser = await createViaForm(
        tenantPage,
        '新建员工',
        createUserEndpoint,
        {
          昵称: nickname,
          邮箱: sharedEmail,
          密码: tenantPassword,
        },
      );
      try {
        assert.notEqual(tenantUser.id, user.id);
        assert.equal(tenantUser.email, sharedEmail);
        await verifyEmailLogin(
          browser,
          entry,
          tenantFront,
          sharedEmail,
          tenantPassword,
          tenantUser,
          tenant.id,
        );
      } finally {
        const xsrf = (await tenantContext.cookies(tenantFront)).find(
          (cookie) => cookie.name === 'XSRF-TOKEN',
        );
        const deleted = await tenantPage.evaluate(
          async ({ url, headers }) =>
            (await fetch(url, { method: 'DELETE', headers })).status,
          {
            url: `/api/identity/users/${tenantUser.id}`,
            headers: {
              Authorization: `Bearer ${tenantAdminToken}`,
              __tenant: tenant.id,
              ...(xsrf && {
                RequestVerificationToken: decodeURIComponent(xsrf.value),
              }),
            },
          },
        );
        assert.equal(deleted, 204, 'tenant user cleanup');
      }
    } catch (tenantErr) {
      await shot(tenantPage, 'zz-tenant-failure').catch(() => undefined);
      console.error('tenant path', new URL(tenantPage.url()).pathname);
      console.error(
        'tenant body',
        (
          await tenantPage
            .locator('body')
            .innerText()
            .catch(() => '')
        ).slice(0, 800),
      );
      throw tenantErr;
    } finally {
      await tenantContext.close();
    }

    assert.deepEqual(errors, []);
    console.log('OK phase2 passed');
    console.log(
      JSON.stringify({ nickname, roleName, tenantName, errors }, null, 2),
    );
  } catch (err) {
    await shot(page, 'zz-failure').catch(() => undefined);
    console.error('FAIL', err);
    console.error('path', new URL(page.url()).pathname);
    console.error('errors', errors);
    console.error(
      'body',
      (
        await page
          .locator('body')
          .innerText()
          .catch(() => '')
      ).slice(0, 800),
    );
    process.exitCode = 1;
  } finally {
    try {
      const xsrf = (await context.cookies(FRONT)).find(
        (cookie) => cookie.name === 'XSRF-TOKEN',
      );
      for (const endpoint of fixtures.reverse()) {
        const deleted = await context.request.delete(FRONT + endpoint, {
          maxRedirects: 0,
          headers: {
            Authorization: `Bearer ${token}`,
            ...(xsrf && {
              RequestVerificationToken: decodeURIComponent(xsrf.value),
            }),
          },
        });
        if (deleted.status() !== 204) {
          console.error(`Cleanup ${endpoint} returned ${deleted.status()}`);
          process.exitCode = 1;
        }
      }
    } finally {
      await browser.close();
    }
  }
}

main();
