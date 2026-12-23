import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';

export async function checkVoucherNavigation(page) {
  await page.goto(new URL('/welcome', page.url()).href);
  const shortcuts = page.getByRole('region', { name: '我的快捷入口' });
  await shortcuts.getByRole('link', { name: '会计凭证' }).waitFor();
  assert.equal(
    await shortcuts.getByRole('link', { name: '会员管理' }).count(),
    0,
  );
  const sidebar = page.getByRole('navigation', { name: '主菜单' });
  const voucher = sidebar.getByRole('link', { name: '会计凭证', exact: true });
  await voucher.waitFor();
  assert.equal(await sidebar.locator('.ant-menu-submenu-title').count(), 0);
  const [response] = await Promise.all([
    page.waitForResponse(
      (r) =>
        r.request().method() === 'POST' &&
        new URL(r.url()).pathname === '/api/app/fin-voucher/query',
    ),
    voucher.click(),
  ]);
  assert.equal(response.status(), 200);
  await page.waitForURL((url) => url.pathname === '/finance/vouchers');
}

export async function checkFinanceAccess({
  manage,
  mine,
  employeeId,
  staffPage,
  readMember,
  customer,
  grid,
}) {
  const policy = 'Finance.Voucher.View';
  const roles = '/api/identity/roles';
  const units = '/api/app/organization-unit';
  const user = `/api/identity/users/${employeeId}`;
  const role = await manage('POST', roles, {
    name: `finance-read-${randomUUID().slice(0, 8)}`,
  });
  const changeRole = (enabled) =>
    manage(
      'PUT',
      `${roles}/${role.id}/permissions`,
      {
        expectedRoleName: role.name,
        expectedIsDefault: false,
        expectedPermissions: [{ name: policy, isGranted: !enabled }],
        permissions: [{ name: policy, isGranted: enabled }],
      },
      204,
    );
  const personal = (isGranted) =>
    manage(
      'PUT',
      `${user}/direct-permissions`,
      { permissions: [{ name: policy, isGranted }] },
      204,
    );
  const hasVoucherMenu = (items) =>
    items.some(
      (entry) =>
        entry.path === '/finance/vouchers' ||
        hasVoucherMenu(entry.children ?? []),
    );
  async function check(allowed, source) {
    const config = await mine('GET', '/api/abp/application-configuration');
    const policies = config.auth.grantedPolicies;
    assert.equal(Boolean(policies[policy]), allowed, source);
    const menu = await mine('GET', '/api/app/my-menu');
    assert.equal(hasVoucherMenu(menu.items), allowed, source);
    await mine(
      'GET',
      '/api/app/fin-voucher?MaxResultCount=1',
      undefined,
      allowed ? 200 : 403,
    );
    for (const action of [
      'Finance.Voucher.Reverse',
      'Finance.Adjust.Approve',
      'Finance.Adjust.ApproveOwn',
    ]) {
      assert.ok(!policies[action], `${source} granted ${action}`);
    }
    await mine(
      'POST',
      `/api/app/fin-voucher/${randomUUID()}/reverse`,
      undefined,
      403,
    );
    await mine('GET', '/api/identity/users?MaxResultCount=1', undefined, 403);
    await mine('POST', '/api/app/member-directory/query', grid, 403);
    assert.deepEqual((await readMember()).member, customer, source);
  }

  const failures = [];
  let department;
  try {
    await check(false, 'New employee');
    await changeRole(true);
    department = await manage('POST', units, { displayName: role.name });
    const unit = `${units}/${department.id}`;
    await manage('POST', `${unit}/roles`, [role.id], 204);
    await manage('POST', `${unit}/members`, [employeeId], 204);
    await check(true, 'Department membership');

    await personal(true);
    await manage('DELETE', `${unit}/role/${role.id}`, undefined, 204);
    await check(true, 'Personal grant after department role removal');
    await personal(false);
    await check(false, 'No remaining grant');

    await manage('POST', `${unit}/roles`, [role.id], 204);
    await personal(true);
    await personal(false);
    await check(true, 'Department role after personal grant removal');
    await manage('DELETE', `${unit}/member/${employeeId}`, undefined, 204);
    await check(false, 'Left department');

    await manage('PUT', `${user}/roles`, { roleNames: [role.name] }, 204);
    await check(true, 'Direct role assignment');
    await checkVoucherNavigation(staffPage);
    await changeRole(false);
    await check(false, 'Role permission revoked');
  } catch (error) {
    failures.push(error);
  }

  for (const [method, path, data] of [
    ['PUT', `${user}/roles`, { roleNames: [] }],
    ...(department ? [['DELETE', `${units}/${department.id}`]] : []),
    ['DELETE', `${roles}/${role.id}`],
  ]) {
    try {
      await manage(method, path, data, 204);
    } catch (error) {
      failures.push(error);
    }
  }
  if (failures.length === 1) throw failures[0];
  if (failures.length)
    throw new AggregateError(failures, 'Finance access checks and cleanup');
}
