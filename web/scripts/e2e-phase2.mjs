/**
 * Phase 2 browser loop: identity CRUD + subdomain tenant.
 * From web/: node scripts/e2e-phase2.mjs. ROLE_TEST_ORIGIN, ROLE_TEST_ADMIN_USER,
 * ROLE_TEST_ADMIN_PASSWORD and PLAYWRIGHT_CHANNEL select the local deployment.
 * Use ROLE_TEST_TENANT_ENTRY=query when OIDC only registers the base origin.
 * Set ROLE_TEST_PUBLIC_REGISTRATION=1 to also exercise an enabled self-registration form.
 */
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';
import { checkDuplicateUserForm } from './check-duplicate-user-form.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const outDir =
  process.env.ROLE_TEST_OUTPUT ?? path.join(__dirname, '..', 'e2e-output');
fs.mkdirSync(outDir, { recursive: true });

const FRONT = new URL(process.env.ROLE_TEST_ORIGIN ?? 'http://localhost:8000')
  .origin;
const ADMIN_USER = process.env.ROLE_TEST_ADMIN_USER ?? 'admin';
const ADMIN_PASS = process.env.ROLE_TEST_ADMIN_PASSWORD ?? '1q2w3E*';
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
  await page
    .locator('input[name$="UserNameOrEmailAddress"]')
    .fill(name, { timeout: 60000 });
  await page.locator('input[type="password"]').fill(password);
  await page.locator('form button[type="submit"]').first().click();
  await page.waitForURL(
    (url) => url.origin === expectedOrigin && url.pathname === '/welcome',
    { timeout: 60000 },
  );
  const storage = await page.context().storageState();
  const account = storage.origins
    .find((entry) => entry.origin === expectedOrigin)
    ?.localStorage.find((item) => item.name.includes('oidc.user:'));
  assert.ok(account, 'OIDC authorization code login failed');
  return JSON.parse(account.value).access_token;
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
    const response = await page.request.get(
      `${origin}/api/abp/application-configuration`,
      { headers },
    );
    assert.equal(response.status(), 200);
    const { currentUser } = await response.json();
    assert.equal(currentUser.id, user.id);
    assert.equal(currentUser.tenantId ?? null, tenantId);
    const options = await page.request.get(
      `${origin}/api/app/account-passkey/creation-options`,
      { headers },
    );
    assert.equal(options.status(), 200);
    const passkeyUser = JSON.parse((await options.json()).json).user;
    assert.equal(passkeyUser.name, email);
    assert.equal(passkeyUser.displayName, user.extraProperties.Nickname);
  } finally {
    await context.close();
  }
}

async function verifyRoleGrant(page, role) {
  const policy = 'AbpIdentity.Users';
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
  const filter = page.getByPlaceholder('输入关键词搜索');
  await filter.fill(role.name);
  await filter.press('Enter');
  const trigger = page.locator(`[id="role-permissions-${role.id}"]`);
  await trigger.waitFor();
  const [initial] = await Promise.all([response('GET'), trigger.click()]);
  assert.ok(initial.ok());
  assert.equal(grant(await initial.json())?.isGranted, false);
  const dialog = page
    .getByRole('dialog')
    .filter({ hasText: `功能权限 · ${role.name}` });
  const nav = dialog.getByRole('navigation', { name: '功能权限菜单' });
  await nav.getByRole('button', { name: /^用户，已授权/ }).click();
  await dialog.locator(`section input[name="${policy}"]`).check();
  // Saving reads once before writing to rebase the draft, then again to verify persistence.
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
      permissions: [{ name: policy, isGranted: true }],
    });
    await dialog.waitFor({ state: 'hidden' });
    const observed = await Promise.all(
      reads.map(async (res) => {
        assert.equal(res.status(), 200);
        return grant(await res.json())?.isGranted;
      }),
    );
    assert.deepEqual(observed, [false, true]);
  } finally {
    page.off('response', recordRead);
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
    await page.goto(`${FRONT}/Account/Register`);
    const form = page
      .locator('form')
      .filter({ has: page.locator('input[name="Nickname"]') });
    const submit = () =>
      Promise.all([
        page.waitForResponse(
          (res) =>
            res.request().method() === 'POST' &&
            new URL(res.url()).pathname === '/Account/Register',
        ),
        form.locator('button[type="submit"]').click(),
      ]);
    await form.locator('[name="Nickname"]').fill(email);
    await form.locator('[name="Input.EmailAddress"]').fill(email);
    await form.locator('[name="Input.Password"]').fill(fixturePassword);
    await submit();
    await form.locator('[name="Nickname"][aria-invalid="true"]').waitFor();
    assert.ok((await form.locator('#nickname-error').innerText()).trim());
    assert.equal((await lookup()).length, 0);
    await form.locator('[name="Nickname"]').fill(nickname);
    await form.locator('[name="Input.Password"]').fill(fixturePassword);
    await submit();
    const rows = await lookup();
    assert.equal(rows.length, 1);
    assert.equal(rows[0].extraProperties.Nickname, nickname);
    const repeatContext = await browser.newContext({ locale: 'zh-CN' });
    try {
      const repeat = await repeatContext.newPage();
      await repeat.goto(`${FRONT}/Account/Register`);
      await repeat.locator('[name="Nickname"]').fill(`other-${nickname}`);
      await repeat
        .locator('[name="Input.EmailAddress"]')
        .fill(email.toUpperCase());
      await repeat.locator('[name="Input.Password"]').fill(fixturePassword);
      const [denied] = await Promise.all([
        repeat.waitForResponse(
          (r) =>
            r.request().method() === 'POST' &&
            new URL(r.url()).pathname === '/Account/Register',
        ),
        repeat.locator('form button[type="submit"]').click(),
      ]);
      assert.ok(denied.status() < 500);
      await repeat.locator('.alert-danger').waitFor();
      assert.deepEqual(
        (await lookup()).map((row) => row.id),
        [rows[0].id],
      );
    } finally {
      await repeatContext.close();
    }
    await verifyEmailLogin(
      browser,
      `${FRONT}/user/login`,
      FRONT,
      email,
      fixturePassword,
      rows[0],
      null,
    );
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
    console.log('1) Host login');
    token = await loginViaAbp(
      page,
      `${FRONT}/user/login`,
      FRONT,
      ADMIN_USER,
      ADMIN_PASS,
    );
    await page.locator('.ant-pro-global-header').waitFor({ timeout: 30000 });
    await shot(page, '01-host-welcome');

    console.log('2) Users CRUD');
    await page.goto(`${FRONT}/identity/users`);
    await page
      .getByRole('button', { name: '新建用户' })
      .waitFor({ timeout: 30000 });
    await page.getByText('admin').first().waitFor({ timeout: 30000 });
    await shot(page, '02-users');
    const user = await createViaForm(page, '新建用户', createUserEndpoint, {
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
    if (process.env.ROLE_TEST_PUBLIC_REGISTRATION === '1') {
      console.log('2b) Public registration and email login');
      await verifyPublicRegistration(browser, page, token, fixtures);
    }

    console.log('3) Roles CRUD');
    await page.goto(`${FRONT}/identity/roles`);
    await page
      .getByRole('button', { name: '新建角色' })
      .waitFor({ timeout: 30000 });
    const role = await createViaForm(page, '新建角色', '/api/identity/roles', {
      名称: roleName,
    });
    fixtures.push(`/api/identity/roles/${role.id}`);
    await shot(page, '04-role-created');

    console.log('4) Role permissions');
    await verifyRoleGrant(page, role);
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
        .getByRole('button', { name: '新建用户' })
        .waitFor({ timeout: 30000 });
      const tenantSearch = tenantPage.getByLabel('搜索用户');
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
        '新建用户',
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
        const deleted = await tenantContext.request.delete(
          `${tenantFront}/api/identity/users/${tenantUser.id}`,
          {
            headers: {
              Authorization: `Bearer ${tenantAdminToken}`,
              __tenant: tenant.id,
              ...(xsrf && {
                RequestVerificationToken: decodeURIComponent(xsrf.value),
              }),
            },
          },
        );
        assert.equal(deleted.status(), 204, 'tenant user cleanup');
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
