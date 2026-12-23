import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import path from 'node:path';
import { chromium } from 'playwright';
import { adminOrigin, loginAsAdmin } from './abp-login.mjs';

assert.ok(['localhost', '127.0.0.1'].includes(new URL(adminOrigin).hostname));
const readOnly = process.argv.includes('--read-only');
const output = process.env.ROLE_TEST_OUTPUT ?? 'e2e-output';
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL ?? 'chrome',
});
const page = await browser.newPage({
  baseURL: adminOrigin,
  locale: 'zh-CN',
  viewport: { width: 1221, height: 901 },
});
page.setDefaultTimeout(12000);
const errors = [];
page.on('pageerror', (error) => errors.push(error.message));
page.on('response', (res) => {
  if (res.status() >= 400 && new URL(res.url()).pathname.startsWith('/api/'))
    errors.push(`${res.status()} ${new URL(res.url()).pathname}`);
});
const shot = (name) =>
  page.screenshot({
    path: path.join(output, `${name}.png`),
    animations: 'disabled',
  });
const nav = page.getByRole('navigation', { name: '主菜单' });
const waitFor = (endpoint, method = 'POST') =>
  page.waitForResponse(
    (res) =>
      new URL(res.url()).pathname === endpoint &&
      res.request().method() === method,
  );
const employees = '/administration/identity/users';
const members = '/administration/members';
const employeeQuery = '/api/app/identity-user-search/query';
const memberQuery = '/api/app/member-directory/query';
const employeeRow = page.getByRole('row').filter({ hasText: '财务小林' });
const memberRow = page.getByRole('row').filter({ hasText: '会员小林' });
async function checkScope(response, field, value) {
  assert.equal(response.status(), 200);
  assert.deepEqual(response.request().postDataJSON().filters, [
    { field, join: 'and', conditions: [{ op: 'eq', value }] },
  ]);
}
const fixtures = [];
let api;
try {
  api = await loginAsAdmin(page);
  const cookies = page.getByRole('button', { name: /^接\s*受$/ });
  if (await cookies.isVisible()) await cookies.click();
  const roots = [
    '工作台',
    '员工与权限',
    '租户管理',
    '平台管理',
    '业务中心',
    '资金与财务',
    '系统运维',
  ];
  const top = nav.locator('ul.ant-menu-root > li');
  await top.last().waitFor();
  assert.deepEqual(
    (await top.allInnerTexts()).map((text) => text.split('\n')[0].trim()),
    roots,
  );
  console.log('1. Default setup-first navigation on desktop');
  await shot('01-workspace');
  await nav.getByText('员工与权限', { exact: true }).click();
  await nav.getByText('员工账号', { exact: true }).click();
  await employeeRow.waitFor();
  assert.equal(
    await page.getByRole('button', { name: /^刷\s*新$/ }).count(),
    0,
  );
  await page.getByRole('button', { name: '列设置' }).waitFor();
  await nav.locator(`a[aria-current="page"][href="${employees}"]`).waitFor();
  const employeeId = await employeeRow.getAttribute('data-row-key');
  assert.ok(employeeId);
  assert.equal(
    await top
      .locator(':scope > .ant-menu-submenu-title[aria-expanded=true]')
      .count(),
    1,
  );
  await shot('02-employees');

  console.log(
    '2. Employee to member and back, exact IDs and clearable filters',
  );
  await employeeRow.getByRole('button', { name: /更多/ }).click();
  const [memberRes] = await Promise.all([
    waitFor(memberQuery),
    page.getByRole('link', { name: '查看关联会员' }).click(),
  ]);
  await memberRow.waitFor();
  const memberId = await memberRow.getAttribute('data-row-key');
  assert.ok(memberId && memberId !== employeeId);
  await checkScope(memberRes, 'id', memberId);
  assert.equal((await memberRes.json()).totalCount, 1);
  await nav.locator(`a[aria-current="page"][href="${members}"]`).waitFor();
  assert.equal(
    await top
      .locator(':scope > .ant-menu-submenu-title[aria-expanded=true]')
      .count(),
    1,
  );
  await shot('03-member');
  assert.equal(await page.getByRole('button', { name: /刷\s*新$/ }).count(), 0);
  const memberSearch = page.getByLabel('搜索会员昵称或会员 ID', {
    exact: true,
  });
  await memberSearch.fill('会员小林');
  const [searched] = await Promise.all([
    waitFor(memberQuery),
    memberSearch.press('Enter'),
  ]);
  assert.equal(searched.request().postDataJSON().keyword, '会员小林');
  const [employeeRes] = await Promise.all([
    waitFor(employeeQuery),
    memberRow.getByRole('link', { name: /查看员工/ }).click(),
  ]);
  await employeeRow.waitFor();
  await checkScope(employeeRes, 'id', employeeId);
  const result = await employeeRes.json();
  assert.equal(result.totalCount, 1);
  assert.equal(result.items[0].memberId, memberId);
  const [cleared] = await Promise.all([
    waitFor(employeeQuery),
    page.getByRole('button', { name: '清空筛选' }).click(),
  ]);
  assert.deepEqual(cleared.request().postDataJSON().filters, []);
  assert.ok((await cleared.json()).totalCount > 1);
  await employeeRow.waitFor();

  const [restored] = await Promise.all([waitFor(memberQuery), page.goBack()]);
  await memberRow.waitFor();
  assert.deepEqual(
    restored.request().postDataJSON(),
    searched.request().postDataJSON(),
  );
  assert.equal(await memberSearch.inputValue(), '会员小林');
  await page.waitForFunction(
    (id) => document.activeElement?.getAttribute('data-row-key') === id,
    memberId,
  );
  assert.ok(!page.url().includes(encodeURIComponent('会员小林')));
  await shot('03-return');
  await Promise.all([waitFor(employeeQuery), page.goForward()]);
  await employeeRow.waitFor();
  assert.equal(await page.getByRole('button', { name: '清空筛选' }).count(), 0);

  console.log('3. Only the selected employee’s sessions and security logs');
  const [sessions] = await Promise.all([
    waitFor('/api/app/identity-session/query'),
    employeeRow.getByRole('button', { name: '登录与安全' }).click(),
  ]);
  await checkScope(sessions, 'userId', employeeId);
  const drawer = page.getByRole('dialog');
  await drawer.getByRole('tab', { name: '登录会话' }).waitFor();
  assert.equal(await drawer.getByText('按用户吊销全部会话').count(), 0);
  const [logs] = await Promise.all([
    waitFor('/api/app/security-log/query'),
    drawer.getByRole('tab', { name: '登录安全日志' }).click(),
  ]);
  await checkScope(logs, 'userName', result.items[0].userName);
  await shot('04-login-security');
  await page.keyboard.press('Escape');
  await drawer.waitFor({ state: 'hidden' });

  if (!readOnly) {
    const tag = randomUUID().slice(0, 8);
    const password = `Aa.7${randomUUID()}`;
    const form = page.getByRole('dialog');
    const save = form.locator('.ant-modal-footer .ant-btn-primary');
    const choose = async (name, option) => {
      await form.getByRole('combobox', { name }).click();
      await page
        .locator('.ant-select-dropdown:visible')
        .getByText(option, { exact: typeof option === 'string' })
        .click();
      if (name === '直接角色') await page.keyboard.press('Escape');
      await page
        .locator('.ant-select-dropdown:visible')
        .waitFor({ state: 'hidden' });
    };

    console.log('4. Hire with two departments, direct and inherited roles');
    const email = `staff-${tag}@example.test`;
    const nickname = `入职测试${tag}`;
    const deptPath = '/api/identity/users/department-options';
    const [departments] = await Promise.all([
      waitFor(deptPath, 'GET'),
      page.getByRole('button', { name: '新建员工' }).click(),
    ]);
    assert.equal(departments.status(), 200);
    const options = await departments.json();
    const dev = '演示·研发部',
      ops = '演示·运营部';
    const units = [dev, ops].map(
      (name) => options.find((item) => item.displayName === name).id,
    );
    await form.getByLabel('昵称', { exact: true }).fill(nickname);
    await form.getByLabel('邮箱', { exact: true }).fill(email);
    await form.getByLabel('密码', { exact: true }).fill(password);
    await form.getByText(/保存时同时开通后台准入/).waitFor();
    await choose('直接角色', 'ou-demo-reader');
    await form.getByRole('combobox', { name: '所属部门' }).fill('研发');
    await page
      .locator('.ant-select-dropdown:visible')
      .getByText(dev, { exact: true })
      .click();
    await form.getByRole('combobox', { name: '所属部门' }).fill('运营');
    await page
      .locator('.ant-select-dropdown:visible')
      .getByText(ops, { exact: true })
      .click();
    await page.keyboard.press('Escape');
    await form.getByText(/演示·研发部授予「ou-demo-reader」/).waitFor();
    await choose('直接角色', '会员查询');
    await shot('05-employee-form');

    const [created] = await Promise.all([
      waitFor('/api/identity/users/by-nickname'),
      save.click(),
    ]);
    assert.ok(created.ok(), `Employee create returned ${created.status()}`);
    const { id } = await created.json();
    assert.ok(id);
    fixtures.push(`/api/identity/users/${id}`);
    const data = created.request().postDataJSON();
    assert.deepEqual(data.roleNames, ['会员查询']);
    assert.deepEqual(data.organizationUnitIds.sort(), [...units].sort());
    assert.equal(data.isActive, true);
    const row = page.getByRole('row').filter({ hasText: nickname });
    await row.getByText('已开通', { exact: true }).waitFor();
    const checkGrants = async (expectedIds) => {
      const roles = await api.get(
        `/api/app/identity-user-admin/${id}/direct-role-names`,
      );
      assert.ok(roles.ok());
      assert.deepEqual((await roles.json()).items, ['会员查询']);
      const depts = await api.get(deptPath, { params: { userId: id } });
      assert.ok(depts.ok());
      const selected = (await depts.json()).filter((unit) => unit.isMember);
      assert.deepEqual(
        selected.map((unit) => unit.id).sort(),
        [...expectedIds].sort(),
      );
    };
    await checkGrants(units);
    console.log('5. Transfer departments while keeping direct roles');
    await row.getByRole('button', { name: /编\s*辑/ }).click();
    await form.getByText(/演示·研发部授予「ou-demo-reader」/).waitFor();
    await form
      .locator('.ant-select-selection-item')
      .filter({ hasText: dev })
      .locator('.ant-select-selection-item-remove')
      .click();
    await form
      .getByText(/演示·研发部授予「ou-demo-reader」/)
      .waitFor({ state: 'hidden' });
    const [edited] = await Promise.all([
      waitFor(`/api/identity/users/${id}/with-departments`, 'PUT'),
      save.click(),
    ]);
    assert.ok(edited.ok(), `Employee edit returned ${edited.status()}`);
    assert.equal(edited.request().postDataJSON().roleNames, undefined);
    await form.waitFor({ state: 'hidden' });
    await checkGrants([units[1]]);

    console.log(
      '6. Tenant creation: stale menu package, retry with edition + package',
    );
    const editionName = `续期测试${tag}`;
    const newEdition = await api.post('/api/app/edition', {
      data: { displayName: editionName },
    });
    assert.ok(newEdition.ok());
    const alternate = await newEdition.json();
    fixtures.push(`/api/app/edition/${alternate.id}`);
    const packages = '/api/app/tenant-package';
    const brokenName = `失效套餐${tag}`;
    const plan = await api.post(packages, { data: { name: brokenName } });
    assert.ok(plan.ok());
    const draft = `${packages}/${(await plan.json()).id}`;
    fixtures.push(draft);
    const choices = await api.get(`${draft}/menu-selection`);
    assert.ok(choices.ok());
    const { tree } = await choices.json();
    const welcome = tree.find((item) => item.path === '/welcome');
    assert.ok(welcome);
    const saved = await api.put(`${draft}/menu-selection`, {
      data: { menuIds: [welcome.id] },
    });
    assert.ok(saved.ok());
    await nav.getByText('租户管理', { exact: true }).click();
    await nav.getByText('租户', { exact: true }).click();
    await page.getByRole('button', { name: '新建租户' }).click();
    const name = `qa${tag}`;
    await form.getByLabel('租户名称', { exact: true }).fill(name);
    await form
      .getByLabel('管理员邮箱', { exact: true })
      .fill(`admin@${name}.example.test`);
    await form.getByLabel('管理员密码', { exact: true }).fill(password);
    await choose('功能版本', '示例·标准版');
    await choose('菜单套餐', new RegExp(brokenName));
    const emptied = await api.put(`${draft}/menu-selection`, {
      data: { menuIds: [] },
    });
    assert.ok(emptied.ok());
    const createPath = '/api/app/tenant/with-options';
    const tenants = '/api/multi-tenancy/tenants';
    const [failed] = await Promise.all([waitFor(createPath), save.click()]);
    assert.equal(failed.status(), 400);
    const { error } = await failed.json();
    assert.equal(error.code, 'Client:ValidationFailed');
    assert.deepEqual(error.validationErrors[0].members, ['packageId']);
    assert.deepEqual(errors, [`${failed.status()} ${createPath}`]);
    errors.pop();
    await form.getByText(/所选套餐没有菜单/).waitFor();
    assert.equal(
      await page.locator('.ant-notification-notice-error').count(),
      0,
    );
    assert.equal(await form.getByLabel('租户名称').inputValue(), name);
    assert.ok((await form.getByLabel('管理员密码').inputValue()) === password);
    const remaining = await api.get(tenants, { params: { Filter: name } });
    assert.ok(remaining.ok());
    assert.equal((await remaining.json()).totalCount, 0);
    await shot('06-stale-package');
    await choose('菜单套餐', /示例·团队协作/);
    const [opened] = await Promise.all([waitFor(createPath), save.click()]);
    assert.ok(opened.ok(), `Tenant create returned ${opened.status()}`);
    const tenant = await opened.json();
    assert.ok(tenant.id);
    fixtures.push(`${tenants}/${tenant.id}`);
    const retry = opened.request().postDataJSON();
    assert.ok(retry.editionId && retry.packageId);
    assert.equal(retry.editionId, failed.request().postDataJSON().editionId);
    assert.notEqual(retry.packageId, failed.request().postDataJSON().packageId);
    const tenantRow = page.getByRole('row').filter({ hasText: name });
    await tenantRow.getByText('示例·标准版', { exact: true }).waitFor();
    await tenantRow.getByText('示例·团队协作', { exact: true }).waitFor();
    await shot('07-provisioned');
    console.log(
      'Renew tenant, preserve menu package and reject outdated changes',
    );
    await tenantRow.getByText('版本与续期').click();
    await choose('功能版本', editionName);
    const expiry = form.getByLabel('版本到期时间', { exact: true });
    await expiry.fill('2035-08-01 12:30:00');
    await expiry.press('Enter');
    const ok = page.locator(
      '.ant-picker-dropdown:visible .ant-picker-ok button',
    );
    if (await ok.isVisible()) await ok.click();
    const endpoint = `/api/app/tenant/${tenant.id}/subscription`;
    const [renewed, refreshed] = await Promise.all([
      waitFor(endpoint, 'PUT'),
      waitFor('/api/app/tenant/query'),
      save.click(),
    ]);
    assert.equal(renewed.status(), 204);
    const submitted = renewed.request().postDataJSON();
    assert.equal(submitted.editionId, alternate.id);
    assert.ok(
      submitted.changeEdition &&
        submitted.changeExpiry &&
        submitted.concurrencyStamp,
    );
    assert.match(submitted.editionEndDateUtc, /^2035-08-01T.+Z$/);
    const updated = (await refreshed.json()).items.find(
      (item) => item.id === tenant.id,
    );
    assert.equal(updated.extraProperties.EditionId, alternate.id);
    assert.equal(updated.extraProperties.PackageName, '示例·团队协作');
    const localExpiry = await page.evaluate(() =>
      new Date(2035, 7, 1, 12, 30, 0).toISOString(),
    );
    assert.equal(submitted.editionEndDateUtc, localExpiry);
    const stored = updated.extraProperties.EditionEndDateUtc;
    assert.equal(
      Date.parse(/(?:Z|[+-]\d\d:\d\d)$/.test(stored) ? stored : `${stored}Z`),
      Date.parse(localExpiry),
    );
    await tenantRow.getByText(/^2035-08-01 12:30:00 UTC/).waitFor();
    await tenantRow.getByText('版本与续期').click();
    assert.equal(await expiry.inputValue(), '2035-08-01 12:30:00');
    await form.getByRole('button', { name: /取\s*消/ }).click();
    await form.waitFor({ state: 'hidden' });
    const stale = await api.put(endpoint, {
      data: {
        ...submitted,
        editionId: retry.editionId,
        editionEndDateUtc: null,
      },
    });
    assert.equal(stale.status(), 409);
    assert.equal((await stale.json()).error.code, 'Client:Conflict');

    await tenantRow.getByText('编辑', { exact: true }).click();
    await form.getByLabel('名称', { exact: true }).fill(`${name}a`);
    const [tenantEdit, afterEdit] = await Promise.all([
      waitFor(`${tenants}/${tenant.id}`, 'PUT'),
      waitFor('/api/app/tenant/query'),
      save.click(),
    ]);
    assert.ok(tenantEdit.ok());
    const maintained = (await afterEdit.json()).items.find(
      (item) => item.id === tenant.id,
    );
    assert.equal(maintained.extraProperties.EditionId, alternate.id);
    assert.equal(
      maintained.extraProperties.EditionEndDateUtc,
      updated.extraProperties.EditionEndDateUtc,
    );
    assert.equal(maintained.extraProperties.PackageName, '示例·团队协作');
    await shot('07-renewed');

    console.log('Check concurrent renewals use the same starting revision');
    const deadlines = ['2036-08-01T04:30:00Z', '2037-08-01T04:30:00Z'];
    const updates = await Promise.all(
      deadlines.map((editionEndDateUtc) =>
        api.put(endpoint, {
          data: {
            changeEdition: false,
            changeExpiry: true,
            concurrencyStamp: maintained.concurrencyStamp,
            editionEndDateUtc,
          },
        }),
      ),
    );
    assert.deepEqual(updates.map((res) => res.status()).sort(), [204, 409]);
    const conflict = updates.find((res) => res.status() === 409);
    assert.equal((await conflict.json()).error.code, 'Client:Conflict');
    await tenantRow.getByText('版本与续期').click();
    await choose('功能版本', '示例·标准版');
    await page
      .locator('.ant-message-success')
      .first()
      .waitFor({ state: 'hidden' });
    const [outdated] = await Promise.all([
      waitFor(endpoint, 'PUT'),
      save.click(),
    ]);
    assert.equal(outdated.status(), 409);
    assert.equal((await outdated.json()).error.code, 'Client:Conflict');
    await page.getByText(/数据已变化，请刷新后重试/).click({ trial: true });
    await form.locator('.ant-btn-loading').first().waitFor({ state: 'hidden' });
    assert.equal(await page.locator('.ant-message-success').count(), 0);
    await form.getByText('示例·标准版', { exact: true }).waitFor();
    assert.deepEqual(errors, [`409 ${endpoint}`]);
    errors.pop();
    const renewalNotice = page.getByText('HTTP 409', { exact: true });
    assert.equal(await renewalNotice.count(), 1);
    await shot('07-stale-renewal');
    await form.getByRole('button', { name: /取\s*消/ }).click();
    await form.waitFor({ state: 'hidden' });
    const reloaded = await api.post('/api/app/tenant/query', {
      data: afterEdit.request().postDataJSON(),
    });
    assert.ok(reloaded.ok());
    const current = (await reloaded.json()).items.find(
      (item) => item.id === tenant.id,
    );
    const winner = deadlines[updates.findIndex((res) => res.status() === 204)];
    assert.notEqual(current.concurrencyStamp, maintained.concurrencyStamp);
    assert.equal(current.extraProperties.EditionId, alternate.id);
    assert.equal(current.extraProperties.PackageName, '示例·团队协作');
    assert.equal(
      current.extraProperties.EditionEndDateUtc.slice(0, 19),
      winner.slice(0, 19),
    );

    console.log(
      'Verify explicit package choice, stale preview, reconfirm and replay',
    );
    await renewalNotice.waitFor({ state: 'hidden' });
    const previewPath = `/api/app/tenant/${tenant.id}/package-preview`;
    const applyPath = `/api/app/tenant/${tenant.id}/apply-package`;
    assert.equal((await api.post(previewPath, { data: {} })).status(), 400);
    assert.equal(
      (await api.post(applyPath, { data: { packageId: null } })).status(),
      400,
    );
    await tenantRow.getByText(`${name}a`, { exact: true }).click();
    await page
      .getByRole('dialog')
      .getByText('应用套餐', { exact: true })
      .click();
    const apply = page
      .getByRole('dialog')
      .filter({ hasText: '覆盖该租户现有的菜单配置' });
    await apply.getByRole('combobox').click();
    const [originalPreview] = await Promise.all([
      waitFor(previewPath),
      page
        .locator('.ant-select-dropdown:visible')
        .getByText('取消套餐并重置为全量菜单')
        .click(),
    ]);
    assert.equal(originalPreview.status(), 200);
    assert.deepEqual(originalPreview.request().postDataJSON(), {
      packageId: null,
    });
    const originalStamp = (await originalPreview.json()).previewStamp;
    assert.ok(originalStamp);
    assert.equal(
      (
        await api.post(applyPath, { data: { previewStamp: originalStamp } })
      ).status(),
      400,
    );
    const concurrentExpiry = '2038-09-01T04:30:00Z';
    const renewal = await api.put(endpoint, {
      data: {
        changeEdition: false,
        changeExpiry: true,
        concurrencyStamp: current.concurrencyStamp,
        editionEndDateUtc: concurrentExpiry,
      },
    });
    assert.equal(renewal.status(), 204);
    const reset = apply.getByRole('button', { name: '重置租户菜单' });
    const [expiredPreview] = await Promise.all([
      waitFor(applyPath),
      reset.click(),
    ]);
    assert.equal(expiredPreview.status(), 409);
    assert.deepEqual(expiredPreview.request().postDataJSON(), {
      packageId: null,
      previewStamp: originalStamp,
    });
    assert.equal((await expiredPreview.json()).error.code, 'Client:Conflict');
    const again = apply.getByRole('button', { name: '重新预览' });
    await again.waitFor();
    assert.ok(await reset.isDisabled());
    await apply
      .getByText('租户或菜单已变化，本次未重置。请重新预览后再确认。')
      .waitFor();
    assert.equal(await page.getByText('HTTP 409', { exact: true }).count(), 0);
    assert.deepEqual(errors, [`409 ${applyPath}`]);
    errors.pop();
    await shot('07-menu-conflict');
    const [freshPreview] = await Promise.all([
      waitFor(previewPath),
      again.click(),
    ]);
    assert.equal(freshPreview.status(), 200);
    const fresh = await freshPreview.json();
    assert.ok(fresh.previewStamp && fresh.previewStamp !== originalStamp);
    assert.ok(fresh.added.length > 0);
    await apply.getByText('查看页面变化').click();
    assert.equal(
      await apply.getByRole('listitem').count(),
      fresh.added.length + fresh.removed.length,
    );
    const [applied, afterReset] = await Promise.all([
      waitFor(applyPath),
      waitFor('/api/app/tenant/query'),
      reset.click(),
    ]);
    assert.equal(applied.status(), 204);
    const finalInput = applied.request().postDataJSON();
    assert.deepEqual(finalInput, {
      packageId: null,
      previewStamp: fresh.previewStamp,
    });
    assert.equal(afterReset.status(), 200);
    const resetTenant = (await afterReset.json()).items.find(
      (row) => row.id === tenant.id,
    );
    assert.ok(resetTenant);
    assert.equal(resetTenant.extraProperties.PackageName ?? null, null);
    assert.equal(resetTenant.extraProperties.EditionId, alternate.id);
    assert.equal(
      resetTenant.extraProperties.EditionEndDateUtc.slice(0, 19),
      concurrentExpiry.slice(0, 19),
    );
    const replay = await api.post(applyPath, { data: finalInput });
    assert.equal(replay.status(), 409);
    assert.equal((await replay.json()).error.code, 'Client:Conflict');
    await apply.waitFor({ state: 'hidden' });

    console.log(
      'Check inactive webhook subscription scope and return to the original query',
    );
    const hooks = '/api/app/webhook-subscription';
    const createdHook = await api.post(hooks, {
      data: {
        webhookUri: `https://example.com/abp-test/${tag}`,
        description: `disabled-${tag}`,
        secret: randomUUID(),
        events: ['workspace.qa'],
        isActive: false,
      },
    });
    assert.ok(
      createdHook.ok(),
      `Create subscription returned ${createdHook.status()}`,
    );
    const source = (await createdHook.json()).id;
    fixtures.push(`${hooks}/${source}`);
    await page.goto('/administration/webhooks');
    const hookSearch = page.getByLabel('搜索Webhook 订阅');
    await hookSearch.fill(`disabled-${tag}`);
    await Promise.all([waitFor(`${hooks}/query`), hookSearch.press('Enter')]);
    const hookRow = page
      .getByRole('row')
      .filter({ hasText: `disabled-${tag}` });
    const [sorted] = await Promise.all([
      waitFor(`${hooks}/query`),
      page.getByRole('columnheader', { name: /地址/ }).click(),
    ]);
    assert.equal(sorted.status(), 200);
    assert.deepEqual(sorted.request().postDataJSON().sort, [
      { field: 'webhookUri', direction: 'asc' },
    ]);
    const [records] = await Promise.all([
      waitFor('/api/app/webhook-send-record/query'),
      hookRow.getByRole('link', { name: '发送记录' }).click(),
    ]);
    await checkScope(records, 'subscriptionId', source);
    await page.getByText(`订阅 ID ${source}`).waitFor();
    await shot('07-hook-records');
    const [scopedSubscription] = await Promise.all([
      waitFor(`${hooks}/query`),
      page.getByRole('tab', { name: '订阅', exact: true }).click(),
    ]);
    await checkScope(scopedSubscription, 'id', source);
    await hookRow.waitFor();
    const [previousTab] = await Promise.all([
      waitFor('/api/app/webhook-send-record/query'),
      page.goBack(),
    ]);
    await checkScope(previousTab, 'subscriptionId', source);
    const [originalQuery] = await Promise.all([
      waitFor(`${hooks}/query`),
      page.goBack(),
    ]);
    assert.deepEqual(
      originalQuery.request().postDataJSON(),
      sorted.request().postDataJSON(),
    );
    await hookRow.waitFor();
    assert.equal(await hookSearch.inputValue(), `disabled-${tag}`);
  }

  console.log('7. Compact desktop and mobile navigation');
  await page.setViewportSize({ width: 1024, height: 620 });
  await page.goto(employees);
  await employeeRow.waitFor();
  await nav.getByText('员工账号', { exact: true }).waitFor();
  for (const [width, height] of [
    [1280, 720],
    [1279, 720],
    [1024, 620],
    [992, 620],
    [991, 620],
    [320, 760],
    [390, 844],
  ]) {
    await page.setViewportSize({ width, height });
    const account = page.locator('header .admin-account-name');
    await account.waitFor();
    if (width < 768) await page.locator('header [aria-label=menu]').waitFor();
    await page.waitForFunction(
      () => {
        const bounds = document
          .querySelector('header .admin-account-name')
          ?.getBoundingClientRect();
        return (
          bounds &&
          bounds.width > 0 &&
          bounds.left >= 0 &&
          bounds.right <= window.innerWidth
        );
      },
      undefined,
      { timeout: 5000 },
    );
    assert.equal(
      await page.locator('.ant-pro-setting-drawer-handle:visible').count(),
      0,
    );
    assert.ok(
      await page.evaluate(
        () => document.documentElement.scrollWidth <= window.innerWidth,
      ),
    );
    await shot(`08-compact-${width}`);
  }
  await employeeRow.getByRole('button', { name: /更多/ }).click();
  const menu = page.locator('.ant-dropdown:visible');
  await menu.getByRole('menuitem', { name: '编辑' }).waitFor();
  await menu.getByRole('menuitem', { name: '登录与安全' }).click();
  await page
    .getByRole('dialog')
    .getByRole('button', { name: '重置密码' })
    .waitFor();
  await page.keyboard.press('Escape');
  await page.getByRole('dialog').waitFor({ state: 'hidden' });
  await page.locator('header .admin-account-name').hover();
  await page.getByRole('menuitem', { name: '主题设置' }).click();
  await page.locator('.ant-drawer-open').waitFor();
  await page.keyboard.press('Escape');
  await page.locator('.ant-drawer-open').waitFor({ state: 'hidden' });
  await page.locator('header [aria-label=menu]').click();
  await nav.getByText('员工账号', { exact: true }).waitFor();
  await nav.getByText('业务中心', { exact: true }).click();
  await nav.getByText('会员管理', { exact: true }).waitFor();
  await nav.getByText('员工账号', { exact: true }).waitFor({ state: 'hidden' });
  await shot('09-mobile-menu');
  await nav.getByText('会员管理', { exact: true }).click();
  await memberRow.waitFor();
  await nav.waitFor({ state: 'hidden' });
  await shot('10-mobile-members');

  console.log('8. Workspace tabs and scheduled job descriptions');
  await page.setViewportSize({ width: 1253, height: 901 });
  await page.goto(members);
  await memberRow.waitFor();
  const workspace = page.locator('#app-main > .admin-workspace');
  const bar = workspace.locator(':scope > .workspace-bar');
  const jobQuery = '/api/app/scheduled-job/query';
  const jobSearch = page.getByLabel('搜索定时作业', { exact: true });
  await bar.getByRole('tab', { name: '工作台' }).click();
  await nav.getByText('平台管理', { exact: true }).click();
  const barSize = await bar.evaluateHandle((node) => {
    const samples = [];
    let frame;
    function sample() {
      const { left, right } = node.getBoundingClientRect();
      const homeRight = node
        .querySelector('.workspace-tab')
        .getBoundingClientRect().right;
      samples.push([left, right, homeRight]);
      frame = requestAnimationFrame(sample);
    }
    sample();
    return () => {
      cancelAnimationFrame(frame);
      return samples;
    };
  });
  await nav.getByText('模块管理', { exact: true }).click();
  await workspace.getByRole('columnheader', { name: '依赖' }).waitFor();
  await nav.getByText('系统运维', { exact: true }).click();
  const [jobs] = await Promise.all([
    waitFor(jobQuery),
    nav.getByText('定时任务', { exact: true }).click(),
  ]);
  assert.equal(jobs.status(), 200);
  const job = (await jobs.json()).items.find((j) =>
    j.jobType.endsWith('.ThumbnailBackfill'),
  );
  assert.ok(job?.description?.includes('缩略图'));
  assert.ok(job.displayName && job.displayName !== job.jobType);
  await page.getByRole('columnheader', { name: '备注' }).waitFor();
  const edges = await barSize.evaluate((stop) => stop());
  await barSize.dispose();
  assert.ok(edges.length > 2);
  for (const [left, right, homeRight] of edges) {
    assert.ok(
      Math.abs(left - edges[0][0]) < 1 && Math.abs(right - edges[0][1]) < 1,
      `切页时标签栏左右边界从 ${edges[0].slice(0, 2)} 变为 ${left},${right}`,
    );
    assert.ok(
      Math.abs(homeRight - edges[0][2]) < 1,
      '刷新按钮移动时工作台宽度发生跳动',
    );
  }
  await jobSearch.fill('缩略图');
  const [filtered] = await Promise.all([
    waitFor(jobQuery),
    jobSearch.press('Enter'),
  ]);
  const jobRow = page.getByRole('row').filter({ hasText: job.description });
  await jobRow.getByText(job.displayName, { exact: true }).waitFor();
  await bar.getByRole('tab', { name: '会员管理' }).click();
  await memberRow.waitFor();
  assert.equal(await jobSearch.count(), 0);
  const [reopened] = await Promise.all([
    waitFor(jobQuery),
    bar.getByRole('tab', { name: '定时任务' }).click(),
  ]);
  assert.deepEqual(
    reopened.request().postDataJSON(),
    filtered.request().postDataJSON(),
  );
  assert.equal(await jobSearch.inputValue(), '缩略图');
  await jobRow.waitFor();
  const workspaceState = () =>
    page.evaluate(() => ({
      url: window.location.href,
      history: window.history.length,
      documentStart: performance.timeOrigin,
      tabs: Array.from(
        document.querySelectorAll('.workspace-bar [role=tab]'),
        (node) => node.textContent,
      ),
    }));
  const before = await workspaceState();
  await jobSearch.fill('未提交的关键词');
  const refreshRequests = [];
  const trackRefresh = (request) => {
    const path = new URL(request.url()).pathname;
    if (
      [jobQuery, '/api/app/my-menu', '/api/admin/module-management'].includes(
        path,
      )
    )
      refreshRequests.push(path);
  };
  page.on('request', trackRefresh);
  const refresh = bar
    .getByRole('tab', { selected: true })
    .locator('..')
    .getByRole('button', { name: '刷新当前页' });
  assert.equal(
    await bar.getByRole('button', { name: '刷新当前页' }).count(),
    1,
  );
  const [refreshed] = await Promise.all([waitFor(jobQuery), refresh.click()]);
  assert.equal(refreshed.status(), 200);
  assert.deepEqual(
    refreshed.request().postDataJSON(),
    filtered.request().postDataJSON(),
  );
  await jobRow.waitFor();
  assert.equal(await jobSearch.inputValue(), '缩略图');
  assert.deepEqual(await workspaceState(), before);
  await shot('11-job-description');
  page.off('request', trackRefresh);
  assert.deepEqual(refreshRequests, [jobQuery]);

  await nav.getByText('员工与权限', { exact: true }).click();
  for (const name of [
    '员工账号',
    '部门',
    '角色',
    '后台菜单管理',
    '登录与安全',
  ]) {
    await nav.getByText(name, { exact: true }).click();
    await bar.getByRole('tab', { name, selected: true }).waitFor();
  }
  await nav.getByText('租户管理', { exact: true }).click();
  await nav.getByText('租户功能版本', { exact: true }).click();
  const active = bar.getByRole('tab', { name: '租户功能版本', selected: true });
  await active.waitFor();
  await workspace.getByRole('columnheader').first().waitFor();
  await bar.getByRole('button', { name: '页面说明' }).waitFor();
  await bar.getByRole('button', { name: '更多已打开页面' }).waitFor();
  await active.click({ trial: true });
  await refresh.click({ trial: true });
  await shot('12-tab-overflow');
  await active.locator('..').getByRole('button', { name: '关闭标签' }).click();
  await bar.getByRole('tab', { name: '登录与安全', selected: true }).waitFor();
  await bar.getByRole('button', { name: '关闭其他' }).click();
  await bar.getByRole('button', { name: '关闭标签' }).click();
  await page.waitForURL((url) => url.pathname === '/welcome');
  await bar.getByRole('tab', { name: '工作台', selected: true }).waitFor();
  assert.equal(await bar.getByRole('tab').count(), 1);

  console.log(
    '9. Tenant list keeps the last successful search, sort and empty result',
  );
  const tenantQuery = '/api/app/tenant/query';
  const [initial] = await Promise.all([
    waitFor(tenantQuery),
    page.goto('/administration/saas/tenants'),
  ]);
  assert.ok((await initial.json()).totalCount > 0);
  const tenantSearch = page.getByLabel('搜索租户', { exact: true });
  const [sorted] = await Promise.all([
    waitFor(tenantQuery),
    workspace.getByRole('columnheader', { name: /^名称/ }).first().click(),
  ]);
  assert.equal(sorted.status(), 200);
  assert.deepEqual(sorted.request().postDataJSON().sort, [
    { field: 'name', direction: 'asc' },
  ]);
  const term = `no-tenant-${randomUUID()}`;
  await tenantSearch.fill(term);
  const [empty] = await Promise.all([
    waitFor(tenantQuery),
    tenantSearch.press('Enter'),
  ]);
  assert.equal((await empty.json()).totalCount, 0);
  const applied = empty.request().postDataJSON();
  assert.equal(applied.keyword, term);
  assert.deepEqual(applied.sort, sorted.request().postDataJSON().sort);
  assert.equal(applied.maxResultCount, 10);
  const emptyList = workspace
    .getByText('暂无数据', { exact: true })
    .filter({ visible: true });
  await emptyList.waitFor();
  await tenantSearch.fill('未提交');
  const [reloaded] = await Promise.all([
    waitFor(tenantQuery),
    refresh.press('Enter'),
  ]);
  assert.deepEqual(reloaded.request().postDataJSON(), applied);
  assert.equal(await tenantSearch.inputValue(), term);
  await emptyList.waitFor();
  assert.ok(!page.url().includes(term));
  await bar.getByRole('tab', { name: '工作台' }).click();
  await bar.getByRole('tab', { name: '工作台', selected: true }).waitFor();
  const [back] = await Promise.all([
    waitFor(tenantQuery),
    bar.getByRole('tab', { name: /租户$/ }).click(),
  ]);
  assert.deepEqual(back.request().postDataJSON(), applied);
  await emptyList.waitFor();
  await shot('13-tenant-list-restored');
  const [reset] = await Promise.all([
    waitFor(tenantQuery),
    workspace.getByRole('button', { name: '清空筛选' }).click(),
  ]);
  assert.equal(reset.request().postDataJSON().keyword, undefined);
  assert.ok((await reset.json()).totalCount > 0);
  assert.equal(await tenantSearch.inputValue(), '');

  assert.deepEqual(errors, []);
  console.log('PASS: workspace');
} catch (error) {
  await shot('failure').catch(() => {});
  throw error;
} finally {
  try {
    for (const url of fixtures.reverse()) {
      const cleanup = await api.delete(url);
      assert.ok(cleanup.ok(), `Cleanup failed for ${url}: ${cleanup.status()}`);
    }
  } finally {
    await api?.dispose();
    await browser.close();
  }
}
