import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';
import {
  HttpTransportType,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from '@microsoft/signalr';
import { chromium, request } from 'playwright';
import { checkFinanceAccess } from './check-finance-access.mjs';

const admin = new URL(process.env.ROLE_TEST_ORIGIN || 'http://localhost:8000');
const replica = process.env.ROLE_TEST_REPLICA_ORIGIN
  ? new URL(process.env.ROLE_TEST_REPLICA_ORIGIN)
  : null;
const member = new URL(
  process.env.MEMBER_TEST_ORIGIN || 'http://127.0.0.1:8010',
);
const otherSite = process.env.MEMBER_TEST_TENANT_ORIGIN
  ? new URL(process.env.MEMBER_TEST_TENANT_ORIGIN)
  : null;
const tenantId = process.env.MEMBER_TEST_TENANT_ID;
const screenshotDir = process.env.ROLE_TEST_OUTPUT;
const bootstrapPassword = process.env.ROLE_TEST_ADMIN_PASSWORD;
assert(
  bootstrapPassword,
  'Set ROLE_TEST_ADMIN_PASSWORD for the isolated database',
);
assert.notEqual(admin.hostname, member.hostname, 'Use different cookie hosts');
if (replica) assert.notEqual(replica.origin, admin.origin);
if (otherSite) {
  assert.ok(
    tenantId,
    'Set MEMBER_TEST_TENANT_ID for the second member service',
  );
  assert.notEqual(otherSite.origin, member.origin);
}
for (const url of [admin, member, otherSite, replica].filter(Boolean))
  assert.ok(
    ['127.0.0.1', 'localhost'].includes(url.hostname),
    'Local deployments only',
  );

const label = `pair-${randomUUID().slice(0, 8)}`;
const email = `${label}@example.test`;
const staffPassword = `T9!${randomUUID()}`;
const memberPassword = `M6!${randomUUID()}`;
const nextPassword = `P7!${randomUUID()}`;
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL || 'chrome',
  headless: true,
});
const settings = { locale: 'zh-CN', ignoreHTTPSErrors: true };
const administrator = await browser.newContext(settings);
const person = await browser.newContext(settings);
const http = await request.newContext({ ignoreHTTPSErrors: true });
const grid = {
  skipCount: 0,
  maxResultCount: 10,
  keyword: label,
  filters: [],
  sort: [],
};

async function employeeForm(ctx, login, password) {
  const page = await ctx.newPage();
  await page.goto(`${admin.origin}/user/login`);
  const field = page.locator('[name="LoginInput.UserNameOrEmailAddress"]');
  try {
    await field.waitFor({ timeout: 15000 });
  } catch (error) {
    console.error(
      'Employee form not loaded',
      new URL(page.url()).pathname,
      await page.title(),
    );
    await capture(page, 'sign-in-error.png');
    throw error;
  }
  await field.fill(login);
  await page.locator('[name="LoginInput.Password"]').fill(password);
  return page;
}

async function loginStaff(ctx, login, password) {
  const page = await employeeForm(ctx, login, password);
  const [response] = await Promise.all([
    page.waitForResponse(
      (r) =>
        new URL(r.url()).pathname === '/Account/Login' &&
        r.request().method() === 'POST',
    ),
    page.locator('form button[type=submit]').first().click(),
  ]);
  if (response.status() !== 302) {
    await page.waitForLoadState();
    const message = await page
      .locator('.alert, .validation-summary-errors')
      .allTextContents();
    assert.fail(
      'Employee sign-in returned ' +
        response.status() +
        ' ' +
        message.join(' ').slice(0, 220),
    );
  }
  await page.waitForURL((url) => url.pathname === '/welcome');
  const entry = (await ctx.storageState()).origins
    .find((item) => item.origin === admin.origin)
    ?.localStorage.find((item) => item.name.includes('oidc.user:'));
  assert(entry, 'No employee session');
  return { page, token: JSON.parse(entry.value) };
}

function employeeApi(token, origin = admin.origin) {
  return async (method, path, data, expected = 200) => {
    const client = await request.newContext({ ignoreHTTPSErrors: true });
    try {
      const result = await client.fetch(origin + path, {
        method,
        data,
        maxRedirects: 0,
        headers: { Authorization: `Bearer ${token.access_token}` },
      });
      if (Array.isArray(expected)) {
        assert.ok(
          expected.includes(result.status()),
          `${method} ${path} returned ${result.status()}`,
        );
        return result.status();
      }
      assert.equal(
        result.status(),
        expected,
        `${method} ${path} returned ${result.status()}`,
      );
      if (expected === 200) return await result.json();
      if (expected === 401) {
        assert.equal(
          (await result.json()).error?.code,
          'Client:AuthenticationRequired',
        );
      }
    } finally {
      await client.dispose();
    }
  };
}

async function assertSingleCommit(submit) {
  const results = await Promise.all([submit([204, 409]), submit([204, 409])]);
  assert.deepEqual(results.sort(), [204, 409]);
}

async function refresh(token, expected) {
  assert.ok(token.refresh_token);
  const result = await http.post(`${admin.origin}/connect/token`, {
    form: {
      client_id: 'AbpAdmin_App',
      grant_type: 'refresh_token',
      refresh_token: token.refresh_token,
    },
  });
  assert.equal(
    result.status(),
    expected,
    'Unexpected employee refresh response',
  );
  const response = await result.json();
  if (expected === 400) assert.equal(response.error, 'invalid_grant');
  return response;
}

async function assertLoginDenied(login, password) {
  const ctx = await browser.newContext(settings);
  try {
    const page = await employeeForm(ctx, login, password);
    const [response] = await Promise.all([
      page.waitForResponse(
        (r) =>
          new URL(r.url()).pathname === '/Account/Login' &&
          r.request().method() === 'POST',
      ),
      page.locator('form button[type=submit]').first().click(),
    ]);
    assert.equal(
      response.status(),
      200,
      'Denied login must stay on the sign-in form',
    );
    await page.locator('[name="LoginInput.Password"]').waitFor();
    assert.doesNotMatch(
      (await page.locator('.alert').allTextContents()).join(' '),
      /操作过于频繁|too many requests/i,
    );
    assert.equal(
      (await ctx.cookies()).some((c) =>
        c.name.includes('Identity.Application'),
      ),
      false,
    );
  } finally {
    await ctx.close();
  }
}

const profilePath = '/api/app/my-membership';
const memberApi = `${member.origin}/api/member`;
const readMember = async () =>
  (await person.request.get(`${memberApi}/session`)).json();
const postMember = async (path, data, status) => {
  const response = await person.request.post(memberApi + path, {
    data,
    headers: { 'X-Member-CSRF': (await readMember()).csrfToken },
  });
  assert.equal(
    response.status(),
    status,
    `${path} returned ${response.status()}`,
  );
  return status === 200 ? response.json() : undefined;
};

async function capture(page, file) {
  if (!screenshotDir) return;
  await mkdir(screenshotDir, { recursive: true });
  await page.screenshot({
    path: join(screenshotDir, file),
    animations: 'disabled',
  });
}

async function verifyTenantBoundary(root, mine, hostMemberId) {
  if (!otherSite) return;
  const ctx = await request.newContext({ ignoreHTTPSErrors: true });
  const base = `${otherSite.origin}/api/member`;
  const session = async () => (await ctx.get(`${base}/session`)).json();
  const write = async (path, data, expected) => {
    const response = await ctx.post(base + path, {
      data,
      headers: { 'X-Member-CSRF': (await session()).csrfToken },
    });
    assert.equal(response.status(), expected, path);
    return response;
  };
  const password = `S6!${randomUUID()}`;
  try {
    for (const via of ['header', 'query']) {
      const denied = await ctx.get(`${admin.origin}/api/app/my-membership`, {
        headers: {
          Authorization: `Bearer ${root.token.access_token}`,
          ...(via === 'header' ? { __tenant: tenantId } : {}),
        },
        params: via === 'query' ? { __tenant: tenantId } : {},
        maxRedirects: 0,
      });
      assert.equal(
        denied.status(),
        403,
        `A host bearer cannot switch tenant by ${via}`,
      );
    }
    await write('/login', { email, password: memberPassword }, 401);
    await write('/register', { email, nickname: label, password }, 201);
    await write('/login', { email, password: memberPassword }, 401);
    await write('/login', { email, password }, 204);
    const tenantMember = (await session()).member;
    assert.notEqual(tenantMember.id, hostMemberId);
    const tenantAdmin = await exchange(root.token, 'impersonation', {
      tenant_id: tenantId,
    });
    const tenantApi = employeeApi(tenantAdmin);
    const local = await tenantApi('GET', '/api/abp/application-configuration');
    assert.equal(local.currentUser.tenantId, tenantId);
    assert.equal(local.extraProperties.employeeSession.direct, false);
    const members = await tenantApi(
      'POST',
      '/api/app/member-directory/query',
      grid,
    );
    assert.deepEqual(
      members.items.map((m) => m.id),
      [tenantMember.id],
    );
    await tenantApi(
      'PUT',
      `/api/app/member-directory/${tenantMember.id}/status`,
      {
        enabled: false,
        expectedVersion: members.items[0].version,
      },
      403,
    );
    const original = await exchange(tenantAdmin, 'impersonation', {});
    const returned = await employeeApi(original)(
      'GET',
      '/api/abp/application-configuration',
    );
    assert.equal(returned.currentUser.userName, 'superadmin');
    assert.equal(returned.currentUser.tenantId ?? null, null);
    assert.equal(returned.extraProperties.employeeSession.direct, true);
    const code = (await (await write('/link-code', { password }, 200)).json())
      .code;
    await mine('POST', `${profilePath}/connect`, { code }, 400);
    assert.equal((await mine('GET', profilePath)).memberId, null);
    const results = (
      await manage('POST', '/api/app/member-directory/query', grid)
    ).items;
    assert.deepEqual(
      results.map((m) => m.id),
      [hostMemberId],
    );
    await write('/logout', {}, 204);
    console.log('   Cross-tenant sign-in, listing and association blocked');
  } finally {
    await ctx.dispose();
  }
}

async function exchange(token, grant, parameters, expected = 200) {
  const result = await http.post(`${admin.origin}/connect/token`, {
    form: { client_id: 'AbpAdmin_App', grant_type: grant, ...parameters },
    headers: { Authorization: `Bearer ${token.access_token}` },
  });
  const response = await result.json();
  assert.equal(
    result.status(),
    expected,
    `${grant} returned ${result.status()} ${response.error || ''}`,
  );
  if (expected === 400) assert.equal(response.error, 'invalid_grant');
  return response;
}

async function checkIndirect(ticket, expectedId) {
  const inspect = employeeApi(ticket);
  const configuration = await inspect(
    'GET',
    '/api/abp/application-configuration',
  );
  assert.equal(configuration.currentUser.id, expectedId);
  assert.equal(configuration.extraProperties.employeeSession.direct, false);
  await inspect('GET', profilePath, undefined, 403);
  await inspect(
    'POST',
    `${profilePath}/connect`,
    { code: '0'.repeat(32) },
    403,
  );
}

async function verifyPendingAccess(staffApi, employeeId) {
  const endpoint = `/api/permission-management/permissions?providerName=U&providerKey=${employeeId}`;
  const setCreator = (isGranted) =>
    manage(
      'PUT',
      endpoint,
      {
        permissions: ['AbpIdentity.Users', 'AbpIdentity.Users.Create'].map(
          (name) => ({ name, isGranted }),
        ),
      },
      204,
    );
  const nickname = `pending-${randomUUID().slice(0, 8)}`;
  const login = `${nickname}@example.test`;
  const password = `Q1!${randomUUID()}`;
  let pending;
  await setCreator(true);
  try {
    pending = await staffApi('POST', '/api/identity/users/by-nickname', {
      email: login,
      nickname,
      password,
      isActive: true,
      lockoutEnabled: true,
    });
    const row = async () =>
      (
        await manage('POST', '/api/app/identity-user-search/query', {
          ...grid,
          keyword: nickname,
        })
      ).items[0];
    assert.equal((await row()).admission, 'pending');
    const admission = `/api/app/employee-access/${pending.id}`;
    await staffApi('PUT', admission, { enabled: true }, 403);
    await manage(
      'PUT',
      `/api/identity/users/${pending.id}/roles`,
      { roleNames: ['admin'] },
      204,
    );
    await assertLoginDenied(login, password);
    await manage(
      'PUT',
      `/api/identity/users/${pending.id}/roles`,
      { roleNames: [] },
      204,
    );
    await manage('PUT', admission, { enabled: true }, 204);
    assert.equal((await row()).admission, 'enabled');
    const ctx = await browser.newContext(settings);
    try {
      const active = await loginStaff(ctx, login, password);
      const granted = await employeeApi(active.token)(
        'GET',
        '/api/abp/application-configuration',
      );
      assert.equal(granted.currentUser.id, pending.id);
      assert.ok(!granted.auth.grantedPolicies['AbpIdentity.Users']);
    } finally {
      await ctx.close();
    }
    console.log(
      '   A pending employee with an admin role is denied until explicitly admitted',
    );
  } finally {
    await setCreator(false);
    if (pending)
      await manage(
        'DELETE',
        `/api/identity/users/${pending.id}`,
        undefined,
        204,
      );
  }
}

const sockets = [];
async function openChannel(origin, token) {
  const channel = new HubConnectionBuilder()
    .withUrl(`${origin}/signalr-hubs/notification`, {
      accessTokenFactory: () => token.access_token,
      transport: HttpTransportType.WebSockets,
    })
    .configureLogging(LogLevel.None)
    .build();
  sockets.push(channel);
  const closed = new Promise((resolve) =>
    channel.onclose(() => resolve(Date.now())),
  );
  const notifications = [];
  const received = new Promise((resolve) => {
    channel.on('ReceiveNotification', (...args) => {
      notifications.push(args);
      resolve();
    });
    channel.on('ReceiveUnreadCount', (...args) => {
      notifications.push(['unexpected unread count', ...args]);
    });
  });
  await channel.start();
  assert.equal(channel.state, HubConnectionState.Connected);
  return { channel, closed, received, notifications };
}

let manage, employee, peer;
try {
  console.log('1. Host bootstrap and public entry points');
  await assertLoginDenied('admin', bootstrapPassword);
  const root = await loginStaff(administrator, 'superadmin', bootstrapPassword);
  manage = employeeApi(root.token);
  const config = await manage('GET', '/api/abp/application-configuration');
  assert.equal(config.currentUser.userName, 'superadmin');
  assert.deepEqual(config.extraProperties.employeeSession, {
    direct: true,
    isBuiltIn: true,
  });
  assert.equal(
    config.auth.grantedPolicies['AbpAdmin.Identity.Users.ManageAccess'],
    true,
  );
  assert.equal(config.auth.grantedPolicies['AbpAdmin.Members'], true);
  await manage(
    'PUT',
    `/api/app/employee-access/${config.currentUser.id}`,
    { enabled: false },
    403,
  );

  console.log('2. Register and sign in through the mobile member site');
  const mobile = await person.newPage();
  await mobile.setViewportSize({ width: 375, height: 812 });
  await mobile.goto(member.origin);
  await mobile.locator('[data-view=register]').click();
  await capture(mobile, 'register.png');
  await mobile.locator('#register-email').fill(email);
  await mobile.locator('#nickname').fill(label);
  await mobile.locator('#register-password').fill(memberPassword);
  await mobile.locator('#register-form button[type=submit]').click();
  await mobile.locator('#login-password').fill(memberPassword);
  await mobile.locator('#login-form button[type=submit]').click();
  await mobile.locator('#profile').waitFor({ state: 'visible' });
  const customer = (await readMember()).member;
  assert.deepEqual(Object.keys(customer).sort(), ['email', 'id', 'nickname']);
  assert.equal(customer.email, email);
  assert.equal(
    (await manage('POST', '/api/app/identity-user-search/query', grid))
      .totalCount,
    0,
  );
  assert.equal(
    await mobile.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
    true,
  );
  const memberCookie = (await person.cookies(member.origin)).find((c) =>
    c.name.endsWith('MemberSession'),
  );
  assert.ok(memberCookie?.httpOnly && memberCookie.sameSite === 'Strict');
  const cookie = `${memberCookie.name}=${memberCookie.value}`;
  const fromMember = await http.get(admin.origin + profilePath, {
    headers: { Cookie: cookie },
  });
  assert.equal(fromMember.status(), 401);
  assert.equal(
    (
      await person.request.post(`${memberApi}/link-code`, {
        data: { password: memberPassword },
      })
    ).status(),
    400,
  );
  const bearer = { Authorization: `Bearer ${root.token.access_token}` };
  assert.equal(
    (await http.get(`${memberApi}/session`, { headers: bearer })).status(),
    401,
  );
  assert.equal(
    (
      await http.get(`${member.origin}/api/identity/users`, { headers: bearer })
    ).status(),
    404,
  );
  await assertLoginDenied(email, memberPassword);

  console.log('3. Same email, distinct staff credentials, no automatic link');
  employee = await manage('POST', '/api/identity/users/by-nickname', {
    email,
    nickname: label,
    password: staffPassword,
    roleNames: [],
    isActive: true,
    lockoutEnabled: true,
  });
  assert.notEqual(employee.id, customer.id);
  const simulation = await exchange(root.token, 'impersonation', {
    user_id: employee.id,
  });
  await checkIndirect(simulation, employee.id);
  await exchange(
    simulation,
    'impersonation',
    { user_id: config.currentUser.id },
    400,
  );
  console.log(
    '   Simulated sign-in cannot associate members or perform another impersonation',
  );
  await assertLoginDenied(email, memberPassword);
  const staff = await loginStaff(person, email, staffPassword);
  const mine = employeeApi(staff.token);
  assert.equal((await mine('GET', profilePath)).memberId, null);
  const limited = await mine('GET', '/api/abp/application-configuration');
  assert.equal(limited.currentUser.id, employee.id);
  assert.deepEqual(limited.extraProperties.employeeSession, {
    direct: true,
    isBuiltIn: false,
  });
  assert.ok(!limited.auth.grantedPolicies['AbpAdmin.Members']);
  await mine('POST', '/api/app/member-directory/query', grid, 403);
  await mine('GET', '/api/identity/users?MaxResultCount=1', undefined, 403);
  const staffRow = async () =>
    (await manage('POST', '/api/app/identity-user-search/query', grid))
      .items[0];
  const memberRow = async () =>
    (await manage('POST', '/api/app/member-directory/query', grid)).items[0];
  assert.equal((await staffRow()).admission, 'enabled');
  const unlinked = await memberRow();
  assert.equal(unlinked.isLinked, false);
  assert.notEqual(unlinked.maskedEmail, email);
  assert.equal((await readMember()).member.id, customer.id);
  await capture(mobile, 'profile.png');
  await verifyTenantBoundary(root, mine, customer.id);
  await verifyPendingAccess(mine, employee.id);

  console.log(
    '4. Generate proof on mobile and confirm in the employee profile',
  );
  const oldCode = await postMember(
    '/link-code',
    { password: memberPassword },
    200,
  );
  await mobile.locator('#association summary').click();
  await mobile.locator('#confirm-password').fill(memberPassword);
  await mobile.locator('#code-form button[type=submit]').click();
  await mobile.locator('#code').waitFor({ state: 'visible' });
  const code = await mobile.locator('#code').inputValue();
  assert.equal(code.length, 32);
  await mine('POST', `${profilePath}/connect`, { code: oldCode.code }, 400);
  await staff.page.goto(`${admin.origin}/account/center`);
  await staff.page.getByRole('tab', { name: '账号关联' }).click();
  await staff.page.getByRole('tab', { name: '关联本人会员' }).click();
  await staff.page.getByLabel('一次性关联码').fill(code);
  await staff.page.getByRole('button', { name: '确认关联本人会员' }).click();
  await staff.page.getByText('已关联本人会员账号').waitFor();
  assert.equal((await mine('GET', profilePath)).memberId, customer.id);
  await manage('POST', `${profilePath}/connect`, { code }, 400);
  assert.equal((await memberRow()).employeeId, employee.id);
  await mine('POST', '/api/app/member-directory/query', grid, 403);
  const profile = await readMember();
  assert.deepEqual(profile.member, customer);
  if (config.auth.grantedPolicies['Finance.Voucher.View']) {
    await checkFinanceAccess({
      manage,
      mine,
      employeeId: employee.id,
      staffPage: staff.page,
      readMember,
      customer,
      grid,
    });
    console.log(
      '   Voucher access follows department, personal and direct role grants',
    );
  } else {
    console.log(
      '   SKIP voucher access checks. Finance.Voucher.View unavailable',
    );
  }
  const firstRefresh = await refresh(staff.token, 200);
  assert.equal(
    (await employeeApi(firstRefresh)('GET', profilePath)).memberId,
    customer.id,
  );

  console.log(
    '5. Member password rotation and freeze do not change employee access',
  );
  await postMember(
    '/password',
    { password: memberPassword, newPassword: nextPassword },
    204,
  );
  assert.equal((await readMember()).member, null);
  await postMember('/login', { email, password: memberPassword }, 401);
  await postMember('/login', { email, password: nextPassword }, 204);
  assert.equal((await mine('GET', profilePath)).memberId, customer.id);
  const ticket = (await person.cookies(member.origin)).find((c) =>
    c.name.endsWith('MemberSession'),
  );
  const updateStatus = async (enabled, version, status = 204) =>
    manage(
      'PUT',
      `/api/app/member-directory/${customer.id}/status`,
      { enabled, expectedVersion: version },
      status,
    );
  await root.page.goto(`${admin.origin}/administration/members`);
  const filter = root.page.getByLabel('搜索会员昵称或会员 ID');
  await filter.fill(label);
  await filter.press('Enter');
  const target = root.page.locator(`tr[data-row-key="${customer.id}"]`);
  await target.getByText(label, { exact: true }).first().waitFor();
  await capture(root.page, 'members.png');
  await target.getByRole('button', { name: /^冻\s*结$/ }).click();
  await root.page.locator('.ant-modal-confirm .ant-btn-primary').click();
  await target.getByText('已冻结', { exact: true }).waitFor();
  assert.equal((await readMember()).member, null);
  assert.equal((await mine('GET', profilePath)).memberId, customer.id);
  await updateStatus(true, unlinked.version, 409);
  const frozen = await memberRow();
  await assertSingleCommit((expected) =>
    updateStatus(true, frozen.version, expected),
  );
  const stale = await http.get(`${memberApi}/session`, {
    headers: { Cookie: `${ticket.name}=${ticket.value}` },
  });
  assert.equal(
    (await stale.json()).member,
    null,
    'Unfreeze must not reactivate old member tickets',
  );
  await postMember('/login', { email, password: nextPassword }, 204);

  console.log(
    '6. A revoked employee cannot refresh or regain a session by being re-enabled',
  );
  const updateAccess = async (enabled, version, expected = 204) =>
    manage(
      'PUT',
      `/api/app/employee-access/${employee.id}`,
      { enabled, expectedVersion: version },
      expected,
    );
  const initial = await staffRow();
  const otherEmail = `other-${randomUUID()}@example.test`;
  const otherPassword = `Q4!${randomUUID()}`;
  peer = await manage('POST', '/api/identity/users/by-nickname', {
    email: otherEmail,
    nickname: 'other-staff',
    password: otherPassword,
    roleNames: [],
    isActive: true,
    lockoutEnabled: true,
  });
  await mine('POST', '/api/app/account-link/link', {
    userNameOrEmail: otherEmail,
    password: otherPassword,
  });
  const switched = await exchange(firstRefresh, 'linked-account', {
    target_user_id: peer.id,
  });
  await checkIndirect(switched, peer.id);
  const renewedSwitch = await refresh(switched, 200);
  await checkIndirect(renewedSwitch, peer.id);
  await exchange(
    switched,
    'linked-account',
    { target_user_id: employee.id },
    400,
  );
  const revoked = [await openChannel(admin.origin, firstRefresh)];
  let unaffected;
  if (replica) {
    revoked.push(await openChannel(replica.origin, firstRefresh));
    revoked.push(await openChannel(replica.origin, renewedSwitch));
    unaffected = await openChannel(replica.origin, root.token);
  }
  for (const { channel } of revoked)
    assert.equal(channel.state, HubConnectionState.Connected);
  const title = `notice-${randomUUID()}`;
  const body = `body-${randomUUID()}`;
  await manage(
    'POST',
    '/api/app/notification-management/send-to-users',
    { userIds: [employee.id], notificationMethods: ['InApp'], title, body },
    204,
  );
  const directSockets = revoked.slice(0, replica ? 2 : 1);
  let timeout;
  try {
    await Promise.race([
      Promise.all(directSockets.map((socket) => socket.received)),
      new Promise((_, reject) => {
        timeout = setTimeout(
          () => reject(new Error('Missing in-app notification signal')),
          20000,
        );
      }),
    ]);
  } finally {
    clearTimeout(timeout);
  }
  const inbox = await employeeApi(firstRefresh)(
    'GET',
    '/api/app/my-notification',
  );
  assert.ok(
    inbox.items.some((item) => item.title === title && item.body === body),
  );

  const started = Date.now();
  await assertSingleCommit((expected) =>
    updateAccess(false, initial.employeeVersion, expected),
  );
  if (replica) {
    for (const token of [firstRefresh, renewedSwitch])
      await employeeApi(token, replica.origin)(
        'GET',
        profilePath,
        undefined,
        401,
      );
  }
  try {
    const times = await Promise.race([
      Promise.all(revoked.map((socket) => socket.closed)),
      new Promise((_, reject) => {
        timeout = setTimeout(
          () =>
            reject(new Error('Employee socket remained open after revocation')),
          5000,
        );
      }),
    ]);
    console.log(
      '   Revoked sockets closed in ms (primary, optional replica and switched account)',
      times.map((time) => time - started),
    );
  } finally {
    clearTimeout(timeout);
  }
  for (const { channel } of revoked)
    assert.equal(channel.state, HubConnectionState.Disconnected);
  for (const socket of directSockets)
    assert.deepEqual(socket.notifications, [[]]);
  if (replica) {
    assert.deepEqual(revoked[2].notifications, []);
    await employeeApi(firstRefresh, replica.origin)(
      'POST',
      '/api/app/my-notification/mark-all-as-read',
      undefined,
      401,
    );
  }
  if (unaffected)
    assert.equal(unaffected.channel.state, HubConnectionState.Connected);
  await mine('GET', profilePath, undefined, 401);
  await employeeApi(switched)('GET', profilePath, undefined, 401);
  await employeeApi(simulation)('GET', profilePath, undefined, 401);
  await assertLoginDenied(email, staffPassword);
  assert.equal((await readMember()).member.id, customer.id);
  assert.equal((await staffRow()).admission, 'revoked');
  await updateAccess(true, initial.employeeVersion, 409);
  await updateAccess(true, (await staffRow()).employeeVersion);
  await mine('GET', profilePath, undefined, 401);
  await refresh(firstRefresh, 400);
  await refresh(renewedSwitch, 400);
  const direct = await browser.newContext(settings);
  try {
    const again = await loginStaff(direct, email, staffPassword);
    assert.equal(
      (await employeeApi(again.token)('GET', profilePath)).memberId,
      customer.id,
    );
    const link = await memberRow();
    await assertSingleCommit((expected) =>
      manage(
        'POST',
        `/api/app/member-directory/${customer.id}/unlink`,
        { employeeId: employee.id, expectedVersion: link.version },
        expected,
      ),
    );
    assert.equal(
      (await employeeApi(again.token)('GET', profilePath)).memberId,
      null,
    );
    assert.equal((await readMember()).member.id, customer.id);
    const proof = await postMember(
      '/link-code',
      { password: nextPassword },
      200,
    );
    await employeeApi(again.token)(
      'POST',
      `${profilePath}/connect`,
      { code: proof.code },
      204,
    );
    await manage(
      'DELETE',
      `/api/identity/users/${employee.id}`,
      undefined,
      204,
    );
    employee = null;
    const deleted = employeeApi(again.token);
    await deleted('GET', profilePath, undefined, 401);
    await deleted('GET', '/api/abp/application-configuration', undefined, 401);
    await refresh(again.token, 400);
    assert.equal(
      (await memberRow()).isLinked,
      false,
      'Employee deletion must detach the member',
    );
    assert.equal((await readMember()).member.id, customer.id);
    await postMember('/logout', {}, 204);
    assert.equal((await readMember()).member, null);
  } finally {
    await direct.close();
  }
  await updateStatus(false, (await memberRow()).version);
  console.log('OK employee/member boundary passed');
} finally {
  try {
    await Promise.allSettled(sockets.map((channel) => channel.stop()));
    if (peer && manage)
      await manage('DELETE', `/api/identity/users/${peer.id}`, undefined, 204);
    if (employee && manage)
      await manage(
        'DELETE',
        `/api/identity/users/${employee.id}`,
        undefined,
        204,
      );
  } finally {
    await Promise.all([http.dispose(), browser.close()]);
  }
}
