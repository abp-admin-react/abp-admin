const el = (id) => document.getElementById(id);
let csrfToken;
let expires;

function message(value = '', error = false) {
  el('message').classList.toggle('error', error);
  el('message').textContent = value;
}

function clearCode() {
  clearTimeout(expires);
  el('code').value = '';
  el('code-result').hidden = true;
}

function view(id) {
  message();
  clearCode();
  document.querySelectorAll('details').forEach((detail) => { detail.open = false; });
  document.querySelectorAll('input[type="password"]').forEach((field) => { field.value = ''; });
  document.querySelectorAll('section').forEach((section) => { section.hidden = section.id !== id; });
  el('logout').hidden = id !== 'profile';
  document.title = id === 'profile' ? '会员中心' : el(id).querySelector('h1').textContent + ' · 会员中心';
}

async function refresh() {
  const response = await fetch('/api/member/session', { cache: 'no-store' });
  if (!response.ok) throw new Error('会员服务暂时不可用，请稍后刷新。');
  const state = await response.json();
  csrfToken = state.csrfToken;
  const member = state.member;
  el('display-name').textContent = member?.nickname ?? '';
  el('email').textContent = member?.email ?? '';
  document.querySelectorAll('#profile [name=email]').forEach((field) => { field.value = member?.email ?? ''; });
  view(member ? 'profile' : 'login');
}

async function post(path, data) {
  const response = await fetch('/api/member/' + path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Member-CSRF': csrfToken },
    body: JSON.stringify(data),
  });
  if (!response.ok) {
    if (response.status === 429) throw new Error('操作频繁，请稍后再试。');
    if (response.status === 401 && path === 'login') throw new Error('邮箱或会员密码不正确，或账号暂时无法登录。');
    const detail = await response.json().catch(() => ({}));
    if (detail.message) throw new Error(detail.message);
    await refresh();
    throw new Error('登录状态已变化，请重新操作。');
  }
  return response;
}

function run(button, action) {
  if (button.disabled) return;
  button.disabled = true;
  message();
  action()
    .catch((error) => message(error instanceof TypeError ? '网络连接失败，请稍后再试。' : error.message, true))
    .finally(() => { button.disabled = false; });
}

function handleForm(id, action) {
  const form = el(id);
  form.addEventListener('submit', (event) => {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(form));
    run(form.querySelector('button[type=submit]'), () => action(data));
  });
}

document.querySelectorAll('[data-view]').forEach((button) => {
  button.addEventListener('click', () => {
    view(button.dataset.view);
    el(button.dataset.view + '-email').focus();
  });
});
handleForm('register-form', async (data) => {
  await post('register', data);
  el('register-form').reset();
  el('login-email').value = data.email;
  view('login');
  message('会员账号已创建，请登录。');
  el('login-password').focus();
});
handleForm('login-form', async (data) => {
  await post('login', data);
  el('login-form').reset();
  await refresh();
});
handleForm('password-form', async ({ password, newPassword }) => {
  await post('password', { password, newPassword });
  await refresh();
  message('会员密码已更新，请重新登录。');
});
handleForm('code-form', async ({ password }) => {
  clearCode();
  const response = await post('link-code', { password });
  const { code, expiresInSeconds } = await response.json();
  el('confirm-password').value = '';
  el('code').value = code;
  el('code-result').hidden = false;
  expires = setTimeout(clearCode, expiresInSeconds * 1000);
  el('code').select();
});
el('copy').addEventListener('click', async () => {
  try {
    await navigator.clipboard.writeText(el('code').value);
    message('关联码已复制。');
  } catch {
    el('code').select();
    message('已选中关联码，请手动复制。');
  }
});
el('logout').addEventListener('click', () => run(el('logout'), async () => {
  await post('logout', {});
  await refresh();
  message('已退出会员账号。');
}));
el('association').addEventListener('toggle', () => {
  if (!el('association').open) {
    clearCode();
    el('confirm-password').value = '';
  }
});
window.addEventListener('pageshow', () => refresh().catch(() => message('无法连接会员服务，请稍后刷新。', true)));
