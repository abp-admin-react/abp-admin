import assert from 'node:assert/strict';
import { runAdminScenario } from './abp-login.mjs';

async function checkResources({ api, fixtures, page, shot, stamp }) {
  for (const resource of [
    'organization-unit',
    'claim-type',
    'security-log',
    'identity-session',
    'audit-log',
    'open-iddict-application',
    'open-iddict-scope',
    'edition',
    'edition/lookup',
    'file-thumbnail/with-thumbnails?FileContainerName=admin',
    'text-template',
    'language',
    'gdpr-request',
    'background-job',
    'virtual-file-explorer?Path=/',
  ]) {
    const response = await api.get(`/api/app/${resource}`);
    console.log('GET', resource, response.status());
    assert.equal(response.status(), 200);
    const result = await response.json();
    if (resource === 'text-template') {
      const template = result[0];
      assert.ok(template?.name);
      const content = await api.get('/api/app/text-template/content', {
        params: { name: template.name },
      });
      assert.equal(content.status(), 200);
      assert.equal((await content.json()).name, template.name);
    }
  }

  for (const route of [
    '/administration/identity/organization-units',
    '/administration/identity/claim-types',
    '/administration/identity/security-logs',
    '/administration/identity/sessions',
    '/administration/audit-logs',
    '/administration/openiddict/applications',
    '/administration/openiddict/scopes',
    '/administration/saas/editions',
    '/administration/saas/tenants',
    '/administration/files',
    '/administration/text-templates',
    '/administration/localization/languages',
    '/account/center',
    '/system/background-jobs',
    '/system/virtual-file-explorer',
    '/administration/features',
  ]) {
    console.log('Open', route);
    await page.goto(route);
    await page.locator('main .ant-pro-page-container').first().waitFor();
    assert.equal(new URL(page.url()).pathname, route);
    await shot(`pro${route.replaceAll('/', '-')}.png`);
  }

  await page.goto('/administration/saas/editions');
  await page.getByRole('button', { name: /新\s*建/ }).click();
  const form = page.getByRole('dialog', { name: '新建版本' });
  const editionName = `标准版${stamp}`;
  await form.getByLabel('名称', { exact: true }).fill(editionName);
  const [created] = await Promise.all([
    page.waitForResponse(
      (r) =>
        new URL(r.url()).pathname === '/api/app/edition' &&
        r.request().method() === 'POST',
    ),
    form.locator('.ant-modal-footer .ant-btn-primary').click(),
  ]);
  assert.ok(created.ok(), `Create edition: ${created.status()}`);
  const edition = await created.json();
  fixtures.push(`/api/app/edition/${edition.id}`);
  assert.equal(edition.displayName, editionName);
  await page.getByText('已创建', { exact: true }).waitFor();
  await page.getByText(editionName, { exact: true }).waitFor();

  for (const [resource, data] of [
    ['edition', { displayName: `API版${stamp}` }],
    ['organization-unit', { displayName: `OU${stamp}` }],
    ['claim-type', { name: `ct${stamp}`, valueType: 0 }],
  ]) {
    const url = `/api/app/${resource}`;
    const response = await api.post(url, { data });
    console.log('POST', resource, response.status());
    assert.ok(response.ok());
    const item = await response.json();
    assert.ok(item.id);
    fixtures.push(`${url}/${item.id}`);
    assert.equal(item.displayName ?? item.name, data.displayName ?? data.name);
  }
}

await runAdminScenario('pro-replica', checkResources);
