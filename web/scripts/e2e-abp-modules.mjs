import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { adminOrigin, runAdminScenario, submitAbpLogin } from './abp-login.mjs';

async function checkModules({
  api,
  browser,
  errors,
  fixtures,
  page,
  shot,
  stamp,
}) {
  await shot('m01-welcome.png');
  for (const route of [
    '/api/setting-ui',
    '/api/setting-management/emailing',
    '/api/setting-management/timezone',
    '/api/feature-management/features?providerName=T',
  ]) {
    const response = await api.get(route);
    console.log('GET', route, response.status());
    assert.equal(response.status(), 200);
    if (route === '/api/setting-ui') {
      const groups = await response.json();
      const account = groups.find((g) => g.groupName === 'Account');
      assert.ok(account?.settingInfos?.length, 'Missing account settings');
    }
  }

  for (const [route, button] of [
    ['/system/notifications?settings=channels', '保存邮件设置'],
    ['/administration/localization/languages?settings=timezone', '保存时区'],
    ['/administration/saas/tenants?settings=policy', /^保\s*存$/],
    ['/administration/identity/security-logs?settings=policy', /^保\s*存$/],
  ]) {
    console.log('Check', route);
    await page.goto(route);
    if (route.includes('security-logs'))
      await page.getByText('无密码登录', { exact: true }).click();
    await page.getByRole('button', { name: button }).waitFor();
  }
  await shot('m02-settings.png');
  const [saved] = await Promise.all([
    page.waitForResponse(
      (r) =>
        new URL(r.url()).pathname === '/api/setting-ui/set-setting-values' &&
        r.request().method() === 'PUT',
    ),
    page.getByRole('button', { name: /^保\s*存$/ }).click(),
  ]);
  assert.equal(saved.status(), 204);
  await page.getByText('设置已保存').waitFor();

  await page.goto('/account/center');
  await page.getByRole('tab', { name: '个人资料' }).waitFor();
  await page.getByRole('tab', { name: '登录与安全' }).click();
  await page.getByRole('tab', { name: /修改密码/ }).click();
  await page.getByRole('button', { name: '修改密码' }).waitFor();
  await shot('m03-account-center.png');

  await page.goto('/administration/features');
  const features = page.getByRole('dialog', { name: '平台功能与额度' });
  await features.waitFor();
  await shot('m04-host-features.png');
  await features.locator('.ant-modal-close').click();

  console.log('Check employee admission, lock and unlock');
  await page.goto('/administration/identity/users');
  await page.getByRole('button', { name: '新建员工' }).click();
  const form = page.getByRole('dialog', { name: '新建员工' });
  const nickname = `lockuser${stamp}`;
  const email = `${nickname}@example.test`;
  const password = `Qa9!${randomUUID()}`;
  await form.getByLabel('昵称', { exact: true }).fill(nickname);
  await form.getByLabel('邮箱', { exact: true }).fill(email);
  await form.getByLabel('密码', { exact: true }).fill(password);
  const [created] = await Promise.all([
    page.waitForResponse(
      (r) =>
        new URL(r.url()).pathname === '/api/identity/users/by-nickname' &&
        r.request().method() === 'POST',
    ),
    form.locator('.ant-modal-footer .ant-btn-primary').click(),
  ]);
  assert.ok(created.ok(), `Create employee: ${created.status()}`);
  const employee = await created.json();
  fixtures.push(`/api/identity/users/${employee.id}`);
  await form.waitFor({ state: 'hidden' });
  const search = page.getByLabel('搜索员工', { exact: true });
  await search.fill(nickname);
  await search.press('Enter');
  const row = page.locator(`tr[data-row-key="${employee.id}"]`);
  for (const [action, operation] of [
    ['冻结', 'lock'],
    ['解冻', 'unlock'],
  ]) {
    await row.getByRole('button', { name: '登录与安全' }).click();
    const security = page.getByRole('dialog').filter({ hasText: '登录与安全' });
    await security
      .getByRole('button', {
        name: new RegExp(action.split('').join('\\s*')),
      })
      .click();
    const dialog = page
      .getByRole('dialog')
      .filter({ hasText: `确认${action}「` });
    const [result, reload] = await Promise.all([
      page.waitForResponse(
        (r) =>
          new URL(r.url()).pathname ===
            `/api/app/identity-user-admin/${employee.id}/${operation}` &&
          r.request().method() === 'POST',
      ),
      page.waitForResponse(
        (r) =>
          new URL(r.url()).pathname === '/api/app/identity-user-search/query' &&
          r.request().method() === 'POST',
      ),
      dialog
        .getByRole('button', {
          name: new RegExp(action.split('').join('\\s*')),
        })
        .click(),
    ]);
    assert.equal(result.status(), 204);
    assert.equal(reload.status(), 200);
    const updated = (await reload.json()).items.find(
      (item) => item.id === employee.id,
    );
    assert.equal(updated.isLocked, operation === 'lock');
    await page.getByText(`已${action}`).first().waitFor();
    await dialog.waitFor({ state: 'hidden' });
    await security.waitFor({ state: 'hidden' });
  }
  await shot('m05-users-lock.png');

  console.log('Check passkey registration and fresh sign-in after unlock');
  const staff = await browser.newPage({
    baseURL: adminOrigin,
    locale: 'zh-CN',
  });
  staff.on('pageerror', (error) => errors.push(error.message));
  const cdp = await staff.context().newCDPSession(staff);
  await cdp.send('WebAuthn.enable');
  await cdp.send('WebAuthn.addVirtualAuthenticator', {
    options: {
      protocol: 'ctap2',
      transport: 'internal',
      hasResidentKey: true,
      hasUserVerification: true,
      isUserVerified: true,
      automaticPresenceSimulation: true,
    },
  });
  await staff.goto('/user/login');
  await submitAbpLogin(staff, adminOrigin, email, password);
  await staff.goto('/account/center');
  await staff.getByRole('tab', { name: '登录与安全' }).click();
  await staff.getByRole('tab', { name: /通行密钥/ }).click();
  const [registered] = await Promise.all([
    staff.waitForResponse(
      (r) => new URL(r.url()).pathname === '/api/app/account-passkey/register',
    ),
    staff.getByRole('button', { name: '注册 Passkey' }).click(),
  ]);
  assert.ok(registered.ok(), `Register passkey: ${registered.status()}`);
  await staff.getByText('browser', { exact: true }).first().waitFor();

  await staff.evaluate(() => localStorage.clear());
  await staff.goto('about:blank');
  await staff.context().clearCookies();
  await staff.goto('/user/login');
  const [configuration] = await Promise.all([
    staff.waitForResponse(
      (r) =>
        new URL(r.url()).pathname === '/api/abp/application-configuration' &&
        r.request().headers().authorization?.startsWith('Bearer '),
    ),
    staff.getByRole('button', { name: '使用 Passkey 登录' }).click(),
  ]);
  assert.equal((await configuration.json()).currentUser.id, employee.id);
  await staff.waitForURL((url) => url.pathname === '/welcome');
  await staff.close();
}

await runAdminScenario('abp-modules', checkModules);
