import assert from 'node:assert/strict';

/** Exercise repeated submissions in the same dialog, including recovery after both fields failed. */
export async function checkDuplicateUserForm(
  page,
  token,
  seed,
  password,
  fixtures,
  screenshotPath,
) {
  const users = '/api/identity/users';
  const endpoint = `${users}/by-nickname`;
  const form = page.getByRole('dialog', { name: '新建用户', exact: true });
  const labels = { nickname: '昵称', email: '邮箱' };
  const nickname = seed.extraProperties.Nickname;
  const prefix = seed.email.split('@')[0];
  const freshEmail = `${prefix}new@example.test`;
  const evidence = [];
  const field = (key) => form.getByLabel(labels[key], { exact: true });
  const fieldErrors = (key) =>
    form
      .locator('.ant-form-item')
      .filter({ has: page.getByLabel(labels[key], { exact: true }) })
      .locator('.ant-form-item-explain-error');

  async function submit() {
    const [response] = await Promise.all([
      page.waitForResponse(
        (r) =>
          new URL(r.url()).pathname === endpoint &&
          r.request().method() === 'POST',
      ),
      form.locator('.ant-modal-footer .ant-btn-primary').click(),
    ]);
    const body = await response.json();
    // Track any successful write before asserting, so unexpected successes also get cleaned up.
    if (response.ok() && body.id) fixtures.push(`${users}/${body.id}`);
    return { response, body };
  }

  async function readFixtureIds() {
    const response = await page.request.get(new URL(users, page.url()).href, {
      headers: { Authorization: `Bearer ${token}` },
      params: { Filter: prefix, MaxResultCount: 10 },
    });
    assert.equal(response.status(), 200);
    const rows = await response.json();
    assert.equal(rows.totalCount, rows.items.length);
    return rows.items.map((row) => row.id).sort();
  }

  await page.getByRole('button', { name: '新建用户' }).click();
  await form.getByLabel('密码', { exact: true }).fill(password);
  for (const [name, email, expected] of [
    [freshEmail, freshEmail, ['nickname']],
    [`other-${freshEmail}`, freshEmail, ['nickname']],
    [nickname, seed.email.toUpperCase(), ['email']],
    [seed.email, seed.email, ['nickname', 'email']],
  ]) {
    await field('nickname').fill(name);
    await field('email').fill(email);
    const { response, body } = await submit();
    assert.equal(response.status(), 400);
    assert.equal(body.error.code, 'Client:ValidationFailed');
    const errors = body.error.validationErrors;
    assert.deepEqual(
      errors.map((error) => error.members).sort(),
      expected.map((key) => [key]).sort(),
    );
    const prompts = {};
    for (const key of Object.keys(labels)) {
      const error = errors.find((item) => item.members.includes(key));
      if (error) {
        assert.ok(
          error.message?.includes(labels[key]),
          `${key} must be identified in its localized prompt`,
        );
        assert.ok(
          [name, email, password].every(
            (value) => !error.message.includes(value),
          ),
          'field prompts must not echo the submitted account data',
        );
        await fieldErrors(key).filter({ hasText: error.message }).waitFor();
        assert.equal(
          (await fieldErrors(key).innerText()).trim(),
          error.message,
        );
        prompts[key] = error.message;
      } else {
        await fieldErrors(key).waitFor({ state: 'hidden' });
      }
    }
    assert.equal(await field('nickname').inputValue(), name);
    assert.equal(await field('email').inputValue(), email);
    assert.equal(
      await page
        .locator('.ant-message-error, .ant-notification-notice-error')
        .count(),
      0,
    );
    assert.deepEqual(await readFixtureIds(), [seed.id]);
    if (expected.length === 2) {
      await form.screenshot({
        path: screenshotPath,
        mask: [form.getByLabel('密码', { exact: true })],
        maskColor: '#737373',
      });
    }
    evidence.push({
      status: response.status(),
      code: body.error.code,
      prompts,
      persistedUsers: 1,
    });
  }

  await field('nickname').fill(nickname);
  await field('email').fill(freshEmail);
  const { response, body } = await submit();
  assert.ok(
    response.ok(),
    `corrected submission returned ${response.status()}`,
  );
  assert.equal(body.extraProperties.Nickname, nickname);
  assert.notEqual(body.userName, seed.userName);
  assert.notEqual(body.id, seed.id);
  assert.equal(body.email, freshEmail);
  await form.waitFor({ state: 'hidden' });
  await page.getByText(nickname, { exact: true }).first().waitFor();
  assert.deepEqual(await readFixtureIds(), [seed.id, body.id].sort());
  evidence.push({
    corrected: true,
    status: response.status(),
    persistedUsers: 2,
  });
  return evidence;
}
