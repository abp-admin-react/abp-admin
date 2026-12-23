import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import path from 'node:path';
import { chromium, request } from 'playwright';

export async function submitAbpLogin(page, expectedOrigin, name, password) {
  assert.ok(password, 'Configure a password for this test account');
  const username = page.locator('input[name$="UserNameOrEmailAddress"]');
  await username.waitFor({ timeout: 60000 });
  assert.equal(new URL(page.url()).origin, expectedOrigin);
  await username.fill(name);
  await page.locator('input[type="password"]').fill(password);
  const [destination] = await Promise.all([
    page
      .waitForEvent('framenavigated', (frame) => frame === page.mainFrame())
      .then((frame) => new URL(frame.url())),
    page.locator('form button[type="submit"]').first().click(),
  ]);
  if (destination.pathname === '/Account/Login') {
    const message = await page.locator('.alert-danger').first().innerText();
    throw new Error(`ABP sign-in rejected: ${message.trim()}`);
  }
  assert.equal(destination.origin, expectedOrigin);
  assert.equal(destination.pathname, '/user/callback');
  await page.waitForURL(
    (url) => url.origin === expectedOrigin && url.pathname === '/welcome',
    { timeout: 60000 },
  );
  const storage = await page.context().storageState();
  const account = storage.origins
    .find((entry) => entry.origin === expectedOrigin)
    ?.localStorage.find((item) => item.name.includes('oidc.user:'));
  assert.ok(account, 'OIDC authorization code login failed');
  const token = JSON.parse(account.value).access_token;
  assert.ok(token, 'Missing access token after OIDC callback');
  return token;
}

export const adminOrigin = new URL(
  process.env.ROLE_TEST_ORIGIN ??
    process.env.WEB_PUBLIC_URL ??
    'http://localhost:8000',
).origin;

export async function loginAsAdmin(page) {
  await page.goto(`${adminOrigin}/user/login`);
  await page.waitForURL((url) => url.pathname === '/Account/Login');
  const token = await submitAbpLogin(
    page,
    adminOrigin,
    process.env.ROLE_TEST_ADMIN_USER ?? 'superadmin',
    process.env.ROLE_TEST_ADMIN_PASSWORD ?? process.env.IDENTITY_ADMIN_PASSWORD,
  );
  await page.getByRole('navigation', { name: '主菜单' }).waitFor();
  return request.newContext({
    baseURL: adminOrigin,
    extraHTTPHeaders: { Authorization: `Bearer ${token}` },
  });
}

export async function runAdminScenario(name, verify) {
  const output = process.env.ROLE_TEST_OUTPUT ?? 'e2e-output';
  const browser = await chromium.launch({
    channel: process.env.PLAYWRIGHT_CHANNEL ?? 'chrome',
  });
  const page = await browser.newPage({
    baseURL: adminOrigin,
    locale: 'zh-CN',
    viewport: { width: 1440, height: 900 },
  });
  const errors = [];
  page.on('pageerror', (error) => errors.push(error.message));
  const fixtures = [];
  const shot = (file, fullPage = false) =>
    page.screenshot({ path: path.join(output, file), fullPage });
  let api;
  try {
    api = await loginAsAdmin(page);
    await verify({
      api,
      browser,
      errors,
      fixtures,
      page,
      shot,
      stamp: randomUUID().slice(0, 8),
    });
    assert.deepEqual(errors, [], 'Uncaught page errors');
  } catch (error) {
    await shot(`${name}-failure.png`, true);
    console.error('Failed on', new URL(page.url()).pathname);
    throw error;
  } finally {
    try {
      for (const url of fixtures.reverse()) {
        const result = await api.delete(url);
        assert.ok(result.ok(), `Cleanup ${url}: ${result.status()}`);
      }
    } finally {
      await api?.dispose();
      await browser.close();
    }
  }
  console.log(`OK ${name} passed`);
}
