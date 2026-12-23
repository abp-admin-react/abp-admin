import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { request } from 'playwright';

const url = new URL(process.env.MEMBER_TEST_ORIGIN || 'http://127.0.0.1:8010');
assert(
  ['http:', 'https:'].includes(url.protocol) &&
    ['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname) &&
    !url.username &&
    !url.password,
  'Use a local, disposable member service',
);
const contexts = [];
async function device(storageState) {
  const http = await request.newContext({
    baseURL: url.origin,
    storageState,
    maxRedirects: 0,
  });
  contexts.push(http);
  async function session() {
    const response = await http.get('/api/member/session').catch(() => {
      throw new Error('No response to member session check');
    });
    assert.equal(response.status(), 200, 'member session');
    return await response.json();
  }
  async function send(path, data, token) {
    const csrf = token ?? (await session()).csrfToken;
    try {
      const response = await http.post(`/api/member/${path}`, {
        data,
        headers: { 'X-Member-CSRF': csrf },
        maxRedirects: 0,
      });
      return response.status();
    } catch {
      throw new Error(`No response to member ${path}`);
    }
  }
  return { session, send, snapshot: () => http.storageState() };
}

function winner(statuses, ok, rejected) {
  const index = statuses.indexOf(ok);
  assert.ok(
    index >= 0 && rejected.includes(statuses[1 - index]),
    `Expected exactly one successful write, got ${statuses.join('/')}`,
  );
  return index;
}

try {
  const devices = [await device(), await device()];
  const [a, b] = devices;
  const email = `race-${randomUUID()}@example.test`;
  const inputs = [
    {
      email: ` ${email.toUpperCase()} `,
      nickname: '会员甲',
      password: `Q1!${randomUUID()}`,
    },
    { email, nickname: '会员乙', password: `Q2!${randomUUID()}` },
  ];
  const tokens = await Promise.all(
    devices.map(async (d) => (await d.session()).csrfToken),
  );
  assert.equal(
    await b.send('register', inputs[0], tokens[0]),
    400,
    'another device’s CSRF token',
  );
  const registrations = await Promise.all(
    devices.map((d, i) => d.send('register', inputs[i], tokens[i])),
  );
  const created = winner(registrations, 201, [409]);
  const { nickname, password } = inputs[created];
  const login = { email, password };
  assert.equal(
    await a.send('login', { email, password: inputs[1 - created].password }),
    401,
  );
  for (const d of devices) assert.equal(await d.send('login', login), 204);
  const first = (await a.session()).member;
  assert.ok(first?.id);
  assert.equal(first.nickname, nickname);
  assert.equal(first.email.toLowerCase(), email);
  assert.equal((await b.session()).member?.id, first.id);
  console.log(
    'One registration won. The resulting profile and password both belong to the winner.',
  );

  const beforeLogout = await device(await a.snapshot());
  assert.equal(await a.send('logout', {}), 204);
  assert.equal((await beforeLogout.session()).member, null);
  assert.equal((await b.session()).member?.id, first.id);
  assert.equal(await a.send('login', login), 204);
  console.log('One device signed out. The other stayed signed in.');

  const oldSessions = await Promise.all(
    devices.map(async (d) => device(await d.snapshot())),
  );
  const candidates = [`Q3!${randomUUID()}`, `Q4!${randomUUID()}`];
  const proofs = await Promise.all(
    devices.map(async (d) => (await d.session()).csrfToken),
  );
  const changes = await Promise.all(
    devices.map((d, i) =>
      d.send('password', { password, newPassword: candidates[i] }, proofs[i]),
    ),
  );
  const changed = winner(changes, 204, [400, 401]);
  for (const d of [...devices, ...oldSessions])
    assert.equal((await d.session()).member, null);
  assert.equal(await a.send('login', login), 401);
  assert.equal(
    await a.send('login', { email, password: candidates[1 - changed] }),
    401,
  );
  assert.equal(
    await a.send('login', { email, password: candidates[changed] }),
    204,
  );
  assert.equal((await a.session()).member?.id, first.id);
  assert.equal(await a.send('logout', {}), 204);
  console.log(
    'Only the successful password change took effect. All earlier sessions were invalidated.',
  );
} finally {
  await Promise.all(contexts.map((c) => c.dispose()));
}
