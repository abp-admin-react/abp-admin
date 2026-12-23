import assert from 'node:assert/strict';
import path from 'node:path';
import { chromium } from 'playwright';
import { adminOrigin, submitAbpLogin } from './abp-login.mjs';

const origin = new URL(adminOrigin);
assert.equal(
  origin.hostname,
  'localhost',
  'Use a loopback admin site with shop.localhost enabled',
);
const output = process.env.ROLE_TEST_OUTPUT ?? 'e2e-output';
const demo = process.env.IDENTITY_UI_DEMO_PASSWORD;
const personas = {
  superadmin: [
    'superadmin',
    process.env.ROLE_TEST_ADMIN_PASSWORD ?? process.env.IDENTITY_ADMIN_PASSWORD,
  ],
  tenant: ['admin', process.env.ROLE_TEST_TENANT_PASSWORD ?? demo],
  finance: [
    'finance@example.test',
    process.env.ROLE_TEST_FINANCE_PASSWORD ?? demo,
  ],
  support: [
    'support@example.test',
    process.env.ROLE_TEST_SUPPORT_PASSWORD ?? demo,
  ],
  department: ['ou-demo-dev', demo],
  employee: ['ou-demo-ops', demo],
};
const users = '/administration/identity/users';
const roles = '/administration/identity/roles';
const units = '/administration/identity/organization-units';
const sessions = '/administration/identity/sessions';
const logs = '/administration/identity/security-logs';
const tenants = '/administration/saas/tenants';
const vouchers = '/finance/vouchers';
const members = '/administration/members';
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL ?? 'msedge',
});

async function run(persona) {
  const [username, password] = personas[persona];
  const baseURL =
    persona === 'tenant' ? `http://shop.localhost:${origin.port}` : adminOrigin;
  const page = await browser.newPage({
    baseURL,
    locale: 'zh-CN',
    viewport: { width: 1221, height: 901 },
  });
  page.setDefaultTimeout(25000);
  const errors = [];
  const requests = [];
  page.on('pageerror', (error) => errors.push(error.message));
  page.on('request', (r) => requests.push(new URL(r.url()).pathname));
  page.on('response', (r) => {
    const url = new URL(r.url());
    if (url.pathname.startsWith('/api/') && r.status() >= 400)
      errors.push([r.status(), url.pathname]);
  });
  const shot = async (name) => {
    await page.evaluate(async () => {
      await new Promise(requestAnimationFrame);
      await Promise.allSettled(
        document
          .getAnimations()
          .filter((a) => Number(a.effect?.getComputedTiming().endTime) < 1000)
          .map((a) => a.finished),
      );
    });
    await page.screenshot({
      path: path.join(output, `${persona}-${name}.png`),
      animations: 'disabled',
    });
  };
  const nav = page.getByRole('navigation', { name: '主菜单' });
  const waitFor = (endpoint) =>
    page.waitForResponse(
      (r) => new URL(r.url()).pathname === endpoint && r.ok(),
    );
  const navEntry = (target) => nav.locator(`a[href="${target}"]`);
  const go = async (target) => {
    await navEntry(target).click();
    await page.waitForURL((url) => url.pathname === target);
    await nav.locator(`a[aria-current="page"][href="${target}"]`).waitFor();
  };
  const close = async () => {
    await page.keyboard.press('Escape');
    await page.getByRole('dialog').waitFor({ state: 'hidden' });
  };

  try {
    await page.goto('/user/login');
    if (persona === 'tenant') await page.getByTestId('abp-login').click();
    const menu = waitFor('/api/app/my-menu');
    await submitAbpLogin(page, baseURL, username, password);
    const roots = (await (await menu).json()).items;
    const flatten = (items) =>
      items.flatMap((i) => [i.path, ...flatten(i.children || [])]);
    const paths = flatten(roots);
    assert(
      !paths.includes('/system/data-dictionary'),
      '默认菜单不展示数据字典',
    );
    await nav.getByText('工作台', { exact: true }).waitFor();
    const cookies = page.getByRole('button', { name: /^接\s*受$/ });
    if (await cookies.isVisible()) await cookies.click();
    const main = page.locator('#app-main');
    await main.getByRole('heading', { name: '工作台' }).waitFor();
    await shot('home');
    if (persona === 'superadmin') {
      for (const route of [users, roles, units, tenants]) {
        await main.locator(`a[href="${route}"]`).waitFor();
      }
      await main.locator(`a[href="${roles}"]`).click();
      const role = page.getByRole('row').filter({ hasText: 'ou-demo-reader' });
      await role.getByText('使用情况').click();
      const panel = page.getByRole('dialog');
      await panel.getByText('直接授予 0 人').waitFor();
      await panel.getByText('使用部门 1 个').waitFor();
      await panel.getByRole('link', { name: 'ou-demo-dev' }).waitFor();
      await shot('usage');
      await panel.getByRole('link', { name: '演示·研发部' }).click();
      await page.waitForURL(
        (url) => url.pathname === units && url.searchParams.has('departmentId'),
      );
      await main.getByRole('link', { name: 'ou-demo-dev' }).waitFor();
      await shot('department');
      const desktop = page.viewportSize();
      await page.setViewportSize({ width: 390, height: 844 });
      await main.getByRole('button', { name: '返回部门列表' }).click();
      await main.getByText('演示·研发部', { exact: true }).click();
      const add = main.getByRole('button', { name: '添加成员' });
      await add.waitFor();
      const bounds = await add.boundingBox();
      assert(bounds && bounds.width >= 60 && bounds.x + bounds.width <= 390);
      await add.click();
      await panel.getByText('添加成员 - 演示·研发部').waitFor();
      await panel.getByRole('button', { name: /取\s*消/ }).click();
      await panel.waitFor({ state: 'hidden' });
      await shot('department-390');
      await page.setViewportSize(desktop);
      await main.getByRole('link', { name: 'ou-demo-dev' }).waitFor();
      await page.goBack();
      await panel.getByRole('link', { name: 'ou-demo-dev' }).click();
      await page.waitForURL(
        (url) => url.pathname === users && url.searchParams.has('employeeId'),
      );
      await page
        .getByRole('row')
        .filter({ hasText: 'ou-demo-dev' })
        .getByText('ou-demo-dev', { exact: true })
        .click();
      await panel.getByText(/ou-demo-reader/).waitFor();
      await panel.getByRole('link', { name: '演示·研发部' }).waitFor();
      await shot('detail');
      await panel.getByRole('button', { name: '登录与安全' }).click();
      await panel.getByText('全部下线').waitFor();
      await panel.getByText('全部下线').click();
      const confirm = page.getByRole('dialog', {
        name: /让「.*ou-demo-dev.*」的全部会话下线/,
      });
      await confirm.getByText(/所有设备上的现有会话/).waitFor();
      await confirm.getByRole('button', { name: /取\s*消/ }).click();
      await confirm.waitFor({ state: 'hidden' });
      assert.equal(
        requests.some((p) => p.includes('revoke-all-by-user')),
        false,
      );
      await close();
      await nav.getByText('登录与安全', { exact: true }).click();
      await main.getByLabel('搜索在线会话').waitFor();
      await navEntry(sessions).waitFor();
      const security = main.getByRole('navigation', { name: '登录与安全' });
      await security.getByRole('link', { name: '登录记录' }).click();
      await main.getByLabel('搜索安全日志').waitFor();
      await navEntry(logs).waitFor();
      await security.getByRole('link', { name: '登录策略' }).click();
      await main.getByText('GitHub 登录', { exact: true }).waitFor();
      assert.equal(await main.locator('input[type=password]').count(), 0);
      await shot('policy');
      await main.getByText('GitHub 登录', { exact: true }).click();
      await main.locator('input[type=password]').first().waitFor();
      await security.getByRole('link', { name: '登录会话' }).click();
      await main.getByLabel('搜索在线会话').waitFor();
      await navEntry(sessions).waitFor();
      await nav.getByText('租户管理', { exact: true }).click();
      await go(tenants);
      await page
        .getByRole('row')
        .filter({ hasText: 'shop' })
        .getByText('shop', { exact: true })
        .click();
      await panel.getByText('版本到期时间').waitFor();
      await panel.getByText('菜单来源').waitFor();
      await shot('tenant');
      await panel.getByText('应用套餐', { exact: true }).click();
      const apply = page
        .getByRole('dialog')
        .filter({ hasText: '覆盖该租户现有的菜单配置' });
      const source = await apply.getByText(/当前来源为/).innerText();
      const target = source.includes('全量菜单')
        ? /^示例·团队协作（\d+ 个菜单）$/
        : /^取消套餐并重置为全量菜单$/;
      await apply.getByRole('combobox').click();
      const [preview] = await Promise.all([
        page.waitForResponse((r) => r.url().endsWith('/package-preview')),
        page.locator('.ant-select-dropdown:visible').getByText(target).click(),
      ]);
      assert.equal(preview.status(), 200);
      const changes = await preview.json();
      await apply
        .getByText(
          `新增 ${changes.added.length} 页，移除 ${changes.removed.length} 页。功能版本和期限保持不变。`,
        )
        .waitFor();
      assert.ok(
        changes.added.length || changes.removed.length,
        'Switching between the demo package and all menus should affect pages',
      );
      await apply.getByText('查看页面变化').click();
      assert.equal(
        await apply.getByRole('listitem').count(),
        changes.added.length + changes.removed.length,
      );
      await shot('package');
      await apply.getByRole('button', { name: /取\s*消/ }).click();
      await apply.waitFor({ state: 'hidden' });
      assert.equal(
        requests.some((p) => p.includes('apply-package')),
        false,
      );
      await close();

      await page.goto('/administration/openiddict/applications');
      await main
        .getByRole('button', { name: '更多操作 AbpAdmin_App', exact: true })
        .click();
      const [tokens] = await Promise.all([
        waitFor('/api/app/open-iddict-token-admin/query-tokens'),
        page
          .locator('.ant-dropdown:visible')
          .getByRole('link', { name: '令牌与授权', exact: true })
          .click(),
      ]);
      await page.waitForURL((url) => url.searchParams.has('applicationId'));
      const selectedId = new URL(page.url()).searchParams.get('applicationId');
      assert.ok(selectedId);
      const byClient = [
        {
          field: 'applicationId',
          join: 'and',
          conditions: [{ op: 'eq', value: selectedId }],
        },
      ];
      assert.deepEqual(tokens.request().postDataJSON().filters, byClient);
      await main.getByText('按用户吊销（所有应用）').waitFor();
      const grants = waitFor(
        '/api/app/open-iddict-token-admin/query-authorizations',
      );
      await main.getByRole('tab', { name: '授权', exact: true }).click();
      assert.deepEqual(
        (await grants).request().postDataJSON().filters,
        byClient,
      );
      await shot('client');
      await main.getByText('查看全部应用').click();
      const application = main.getByRole('combobox', { name: '应用' });
      assert.equal(await application.count(), 0);
      await main.getByRole('button', { name: '限定范围' }).click();
      await application.waitFor();

      await page.goto('/administration/localization/languages');
      const translate = main.getByRole('link', { name: '翻译此语言' }).first();
      const culture = new URL(
        await translate.getAttribute('href'),
        baseURL,
      ).searchParams.get('culture');
      assert.ok(culture);
      const texts = waitFor('/api/app/language-text/query');
      await translate.click();
      assert.equal(
        new URL((await texts).url()).searchParams.get('cultureName'),
        culture,
      );
      await main.getByLabel('目标语言').first().waitFor();
      await shot('language');

      await page.goto('/collection/orders');
      await main.getByRole('tab', { name: '全部订单' }).waitFor();
      assert.equal(
        await main.getByRole('tab', { name: '我的余额流水' }).count(),
        0,
      );
      await main.getByRole('tab', { name: '本人记录（后台账号）' }).click();
      await main.getByText('当前后台账号', { exact: true }).waitFor();
      await main.getByRole('tab', { name: '我的余额流水' }).click();
      await main.getByText(/不包含关联会员的资产/).waitFor();
      await shot('owner');

      await page.goto('/system/notifications');
      await main.getByRole('button', { name: '发送通知 / 公告' }).click();
      const send = page.getByRole('dialog', { name: '发送通知 / 公告' });
      const all = send.getByRole('radio', { name: '全部后台账号' });
      assert.equal(await all.isChecked(), false);
      assert.equal(await send.getByLabel('标题').count(), 0);
      await send.getByRole('radio', { name: '角色直授成员' }).click();
      await send.getByRole('combobox', { name: '目标角色' }).click();
      await page
        .locator('.ant-select-item-option-content')
        .filter({ hasText: 'ou-demo-reader' })
        .click();
      await send.getByRole('checkbox', { name: '站内信' }).check();
      await send.getByLabel('标题', { exact: true }).fill('本机只读范围核对');
      await send
        .getByLabel('正文', { exact: true })
        .fill('核对结束后返回，不发送。');
      const count = waitFor(
        '/api/app/notification-management/preview-audience',
      );
      await send.getByRole('button', { name: '核对接收范围' }).click();
      const roleAudience = await count;
      assert.equal(roleAudience.request().postDataJSON().targetType, 'Role');
      assert.equal((await roleAudience.json()).count, 0);
      await page.getByText(/当前范围没有符合条件的后台账号/).waitFor();
      for (const [label, field, option, type, scope] of [
        [
          '部门直属成员',
          '目标部门',
          '演示·研发部',
          'OrganizationUnit',
          /演示·研发部.*直属成员，不含下级部门/,
        ],
        ['指定账号', '接收用户', 'ou-demo-dev', 'Users', /指定的后台账号/],
      ]) {
        await send.getByRole('radio', { name: label }).click();
        await send
          .getByText(/当前范围没有符合条件的后台账号/)
          .waitFor({ state: 'hidden' });
        const select = send.getByRole('combobox', { name: field });
        await select.click();
        await page
          .locator(
            '.ant-select-dropdown:visible .ant-select-item-option-content',
          )
          .filter({ hasText: option })
          .click();
        if (type === 'Users') await select.press('Escape');
        const next = waitFor(
          '/api/app/notification-management/preview-audience',
        );
        await send.getByRole('button', { name: '核对接收范围' }).click();
        const res = await next;
        const selection = res.request().postDataJSON();
        assert.equal(selection.targetType, type);
        assert.equal((await res.json()).count, 1);
        const one = page.getByRole('dialog', {
          name: '确认向约 1 个后台账号发送？',
        });
        await one.getByText(scope).waitFor();
        await one.getByRole('button', { name: '返回修改' }).click();
        await one.waitFor({ state: 'hidden' });
      }
      await all.click();
      const everyone = waitFor(
        '/api/app/notification-management/preview-audience',
      );
      await send.getByRole('button', { name: '核对接收范围' }).click();
      const result = await everyone;
      assert.deepEqual(result.request().postDataJSON(), { targetType: 'All' });
      const audience = await result.json();
      assert.ok(audience.count >= 5 && !audience.tenantId);
      const summary = page.getByRole('dialog', {
        name: `确认向约 ${audience.count} 个后台账号发送？`,
      });
      await summary.getByText(/宿主平台.*全部后台账号/).waitFor();
      await shot('audience');
      await summary.getByRole('button', { name: '返回修改' }).click();
      await summary.waitFor({ state: 'hidden' });
      assert.equal(
        await send.getByLabel('标题', { exact: true }).inputValue(),
        '本机只读范围核对',
      );
      await send.getByRole('button', { name: /取\s*消/ }).click();
      assert.ok(
        !requests.some(
          (p) => p.endsWith('/broadcast') || p.endsWith('/send-to-users'),
        ),
      );
    } else if (persona === 'tenant') {
      assert.ok(paths.includes(users) && !paths.includes(tenants));
      assert.equal(await main.locator(`a[href="${tenants}"]`).count(), 0);
      const [employees] = await Promise.all([
        waitFor('/api/app/identity-user-search/query'),
        main.locator(`a[href="${users}"]`).click(),
      ]);
      const rows = (await employees.json()).items;
      assert.ok(rows.some((r) => r.isBuiltIn && r.userName === 'admin'));
      assert.ok(
        rows.every(
          (r) =>
            !['superadmin', 'ou-demo-dev', 'ou-demo-ops'].includes(r.userName),
        ),
      );
      await main.getByText('租户管理员', { exact: true }).first().waitFor();
      await shot('staff');
      if (paths.includes(sessions) && paths.includes(logs)) {
        await page.goto(sessions);
        await main.getByLabel('搜索在线会话').waitFor();
        const security = main.getByRole('navigation', { name: '登录与安全' });
        const [audit] = await Promise.all([
          waitFor('/api/app/security-log/query'),
          security.getByRole('link', { name: '登录记录' }).click(),
        ]);
        await main.getByLabel('搜索安全日志').waitFor();
        await navEntry(logs).waitFor();
        const events = (await audit.json()).items;
        assert.ok(events.every((row) => row.userName !== 'superadmin'));
        await security.getByRole('link', { name: '登录会话' }).click();
        await navEntry(sessions).waitFor();
        await main.getByLabel('搜索在线会话').waitFor();
      } else if (!paths.includes(sessions) && !paths.includes(logs)) {
        assert.ok(!requests.includes('/api/app/security-log/query'));
        assert.ok(!requests.includes('/api/app/identity-session/query'));
      }
    } else if (persona === 'employee') {
      assert.ok(!paths.includes(users) && !paths.includes(roles));
      await main.getByRole('link', { name: '个人中心' }).click();
      await main.getByRole('tab', { name: '个人资料' }).waitFor();
      await shot('profile');
    } else {
      const route =
        persona === 'finance'
          ? vouchers
          : persona === 'support'
            ? members
            : units;
      assert.ok(
        paths.includes(route) &&
          !paths.includes(users) &&
          !paths.includes(tenants),
      );
      const root = nav.locator('ul.ant-menu-root > li');
      assert.equal(await root.count(), 2);
      assert.equal(
        await root.locator('.ant-menu-submenu-title').count(),
        0,
        paths.filter(Boolean).join(' '),
      );
      const records =
        persona === 'support'
          ? waitFor('/api/app/member-directory/query')
          : null;
      await go(route);
      if (records) {
        const rows = (await (await records).json()).items;
        assert.ok(rows.length >= 2 && rows.every((r) => !r.employeeId));
        const member = main.getByRole('button', {
          name: '会员小林',
          exact: true,
        });
        await member.waitFor();
        assert.equal(
          await main.getByRole('link', { name: /查看员工/ }).count(),
          0,
        );
        assert.equal(
          await main
            .getByRole('button', { name: /^(冻\s*结|解\s*冻|解除关联)$/ })
            .count(),
          0,
        );
        assert.equal(
          await main.getByRole('columnheader', { name: '操作' }).count(),
          0,
        );
        await member.click();
        const info = page.getByRole('dialog');
        const selected = rows.find((row) => row.nickname === '会员小林');
        assert.ok(selected?.id);
        await info.getByText(/会员状态/).waitFor();
        await info
          .getByTitle(`会员小林 · ${selected.id}`, { exact: true })
          .waitFor();
        await info
          .getByRole('button', { name: '复制会员 ID（会员小林）' })
          .waitFor();
        assert.equal(await info.getByText(/员工 ID/).count(), 0);
        assert.equal(
          await info.getByRole('button', { name: /复制员工 ID/ }).count(),
          0,
        );
        assert.equal(
          await info.getByRole('link', { name: '查看员工' }).count(),
          0,
        );
        await info.getByRole('button', { name: /关\s*闭/ }).click();
        await info.waitFor({ state: 'hidden' });
      } else if (persona === 'finance') {
        await main.getByLabel('搜索会计凭证').waitFor();
        assert.equal(await main.getByText('新建调账').count(), 0);
        const voucher = nav.getByRole('link', {
          name: '会计凭证',
          exact: true,
        });
        await voucher.waitFor();
        const collapse = page.locator(
          '.ant-pro-sider-collapsed-button:visible',
        );
        await collapse.click();
        await page.locator('aside.ant-layout-sider-collapsed').waitFor();
        await voucher.focus();
        assert.equal(await voucher.getAttribute('aria-current'), 'page');
        await shot('collapsed');
        await collapse.click();
        await page
          .locator('aside.ant-layout-sider-collapsed')
          .waitFor({ state: 'hidden' });
      } else {
        await main.getByText('演示·研发部', { exact: true }).first().click();
        await main
          .getByText('查看和维护部门成员需要员工查询权限。', { exact: true })
          .waitFor();
        assert.equal(await main.getByLabel('搜索部门成员').count(), 0);
        assert.equal(await main.getByText('添加成员').count(), 0);
        assert.equal(await main.getByText('ou-demo-dev').count(), 0);
        assert.equal(
          requests.some((p) => p.endsWith('/query-members')),
          false,
        );
      }
      await main
        .locator('.ant-spin-spinning:visible')
        .first()
        .waitFor({ state: 'hidden' });
      await shot('direct');
      await page.setViewportSize({ width: 390, height: 844 });
      await page.locator('header [aria-label=menu]').click();
      await navEntry(route).click({ trial: true });
      await shot('mobile');
      await navEntry(route).click();
      await nav.waitFor({ state: 'hidden' });
      assert.ok(
        await page.evaluate(
          () => document.documentElement.scrollWidth <= innerWidth,
        ),
      );
      if (persona === 'finance') {
        await page.goto('/account/center');
        await page.getByRole('tab', { name: '登录与安全' }).click();
        await page.getByText('验证器应用', { exact: true }).waitFor();
        assert.ok(
          !requests.some(
            (p) =>
              p.includes('reset-authenticator-key') ||
              p.includes('creation-options'),
          ),
        );
        await shot('security');
        await page.getByRole('tab', { name: '账号关联' }).click();
        await page.getByText('关联本人会员', { exact: true }).click();
        await page.getByText('已关联本人会员账号').waitFor();
        await shot('membership');
      }
    }
    assert.deepEqual(errors, []);
    console.log(`PASS ${persona} (${roots.length} visible roots)`);
  } catch (error) {
    await shot('failure').catch(() => {});
    console.log(
      persona,
      new URL(page.url()).pathname,
      errors,
      error.message.split('\n')[0],
    );
    throw error;
  } finally {
    await page.close();
  }
}
try {
  const selected = process.argv.slice(2);
  for (const name of selected.length ? selected : Object.keys(personas))
    await run(name);
} finally {
  await browser.close();
}
