import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import { beforeEach, expect, it, vi } from 'vitest';
import type { OpenIddictApplicationDto } from '@/abp/openIddictApplications';
import ApplicationsPage from './index';

const api = vi.hoisted(() => ({
  access: vi.fn(),
  query: vi.fn(),
  getScopes: vi.fn(),
  remove: vi.fn(),
  update: vi.fn(),
  getLifetime: vi.fn(),
  generate: vi.fn(),
}));

vi.mock('@umijs/max', () => ({ useAccess: api.access }));
vi.mock('@/abp/openIddictApplications', () => ({
  queryOpenIddictApplications: api.query,
  getOpenIddictScopeAll: api.getScopes,
  getOpenIddictApplicationTokenLifetime: api.getLifetime,
  generateOpenIddictAccessToken: api.generate,
  deleteOpenIddictApplication: api.remove,
  createOpenIddictApplication: vi.fn(),
  updateOpenIddictApplication: api.update,
  updateOpenIddictApplicationTokenLifetime: vi.fn(),
}));
vi.mock('@/components/PermissionModal', () => ({
  default: ({
    providerName,
    providerKey,
    onClose,
  }: {
    providerName: string;
    providerKey: string;
    onClose: () => void;
  }) => (
    <button type="button" onClick={onClose}>
      {providerName}/{providerKey}
    </button>
  ),
}));

const app: OpenIddictApplicationDto = {
  id: 'row-a',
  clientId: 'Portal',
  displayName: '示例',
  clientType: 'public',
  consentType: 'implicit',
};
const full = {
  canManageOpenIddictApplications: true,
  canUpdateOpenIddictApplication: true,
  canCreateOpenIddictApplication: true,
  canManageOpenIddictApplicationPermissions: true,
  canDeleteOpenIddictApplication: true,
  canGenerateOpenIddictAccessToken: true,
};
async function show(access: Record<string, boolean>, items = [app]) {
  api.access.mockReturnValue(access);
  api.query.mockResolvedValue({ items, totalCount: items.length });
  render(
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        <ApplicationsPage />
      </App>
    </ConfigProvider>,
  );
  await screen.findByText('Portal');
}

beforeEach(() => {
  vi.resetAllMocks();
  api.getLifetime.mockResolvedValue({ accessTokenLifetime: 120 });
  api.getScopes.mockResolvedValue({ items: [] });
});

it('公开应用不显示密钥，保存仍保留未访问的授权范围和回调地址', async () => {
  const record = {
    ...app,
    applicationType: 'web',
    redirectUris: 'https://example.test/auth',
    scopes: ['openid'],
  };
  await show(full, [record]);
  fireEvent.click(screen.getByRole('button', { name: '编辑 Portal' }));
  const panel = within(await screen.findByRole('dialog'));
  expect(panel.queryByLabelText('客户端密钥')).toBeNull();
  fireEvent.click(panel.getByRole('button', { name: /保\s*存/ }));
  await waitFor(() => expect(api.update).toHaveBeenCalledOnce());
  expect(api.update.mock.calls[0][1]).not.toHaveProperty('clientSecret');
  expect(api.update.mock.calls[0][1]).toMatchObject({
    scopes: ['openid'],
    redirectUris: record.redirectUris,
  });
});

it('机密客户端留空不发送密钥，转为公开前可取消移除凭据', async () => {
  await show(full, [
    { ...app, clientType: 'confidential', applicationType: 'web' },
  ]);
  fireEvent.click(screen.getByRole('button', { name: '编辑 Portal' }));
  const panel = within(await screen.findByRole('dialog'));
  const secret = await panel.findByPlaceholderText('留空保留已有凭据');
  fireEvent.change(secret, { target: { value: 'unsaved' } });
  fireEvent.change(secret, { target: { value: '' } });
  const type = panel.getByRole('combobox', { name: /客户端类型/ });
  fireEvent.mouseDown(type);
  fireEvent.click(await screen.findByText('公开（public）'));
  expect(panel.queryByPlaceholderText('留空保留已有凭据')).toBeNull();
  fireEvent.click(panel.getByRole('button', { name: /保\s*存/ }));
  fireEvent.click(await screen.findByRole('button', { name: '返回编辑' }));
  expect(api.update).not.toHaveBeenCalled();
  fireEvent.mouseDown(type);
  fireEvent.click(
    await screen.findByText('机密（confidential）', {
      selector: '.ant-select-item-option-content',
    }),
  );
  expect(await panel.findByPlaceholderText('留空保留已有凭据')).toHaveValue('');
  fireEvent.click(panel.getByRole('button', { name: /保\s*存/ }));
  await waitFor(() => expect(api.update).toHaveBeenCalledOnce());
  expect(api.update.mock.calls[0][1]).not.toHaveProperty('clientSecret');
});

it('只读访问只提供生命周期查看，既不请求范围也不渲染空菜单', async () => {
  await show({ canManageOpenIddictApplications: true });
  expect(screen.getByText('公开')).toBeVisible();
  expect(screen.getByText('隐式同意')).toBeVisible();
  expect(
    screen.queryByRole('button', { name: /新建应用|更多操作|编辑/ }),
  ).toBeNull();
  expect(api.getLifetime).not.toHaveBeenCalled();
  fireEvent.click(
    screen.getByRole('button', { name: 'Token 生命周期 Portal' }),
  );
  const panel = await screen.findByRole('dialog');
  await waitFor(() => expect(api.getLifetime).toHaveBeenCalledWith('row-a'));
  expect(within(panel).queryByRole('spinbutton')).toBeNull();
  expect(api.getScopes).not.toHaveBeenCalled();
});

it('二级操作按行绑定，权限使用客户端 ID，删除点取消不发送请求', async () => {
  await show(full, [app, { ...app, id: 'row-b', clientId: 'Console' }]);
  expect(screen.getByRole('button', { name: '编辑 Console' })).toBeVisible();
  expect(screen.queryByRole('menuitem')).toBeNull();
  const more = screen.getByRole('button', { name: '更多操作 Console' });
  fireEvent.click(more);
  fireEvent.click(await screen.findByRole('menuitem', { name: '权限' }));
  expect(screen.queryByText('C/Portal')).toBeNull();
  fireEvent.click(await screen.findByText('C/Console'));
  fireEvent.click(more);
  fireEvent.click(await screen.findByRole('menuitem', { name: '删除' }));
  const dialog = await screen.findByRole('dialog');
  expect(dialog).toHaveTextContent('删除应用“Console”？');
  expect(api.remove).not.toHaveBeenCalled();
  fireEvent.click(within(dialog).getByRole('button', { name: /取\s*消/ }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(api.remove).not.toHaveBeenCalled();
});

it.each([
  ['public', true, true, false],
  ['confidential', false, true, false],
  ['confidential', true, false, false],
  ['confidential', true, true, true],
] as const)(
  '客户端 %s 凭据流程 %s 生成权限 %s 时，菜单入口 %s',
  async (clientType, flow, allowed, shown) => {
    await show({ ...full, canGenerateOpenIddictAccessToken: allowed }, [
      {
        ...app,
        clientType,
        allowClientCredentialsFlow: flow,
        scopes: ['scope-a'],
      },
    ]);
    fireEvent.click(screen.getByRole('button', { name: '更多操作 Portal' }));
    await screen.findByRole('menuitem', { name: '权限' });
    const generate = screen.queryByRole('menuitem', {
      name: '生成 Access Token',
    });
    expect(Boolean(generate)).toBe(shown);
    if (generate) {
      fireEvent.click(generate);
      const dialog = await screen.findByRole('dialog');
      expect(dialog).toHaveTextContent('生成 Access Token - Portal');
      fireEvent.click(
        within(dialog).getByRole('button', { name: /cancel|取\s*消/i }),
      );
      await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    }
    expect(api.generate).not.toHaveBeenCalled();
  },
);

it('缺少应用权限管理授权时，创建和编辑入口一起隐藏', async () => {
  await show({
    ...full,
    canManageOpenIddictApplicationPermissions: false,
    canManageOpenIddictScopes: true,
  });
  expect(screen.queryByRole('button', { name: /新建应用|编辑/ })).toBeNull();
  fireEvent.click(screen.getByRole('button', { name: '更多操作 Portal' }));
  expect(
    await screen.findByRole('menuitem', { name: 'Token 生命周期' }),
  ).toBeInTheDocument();
  expect(screen.queryByRole('menuitem', { name: '权限' })).toBeNull();
  expect(api.getScopes).not.toHaveBeenCalled();
});

it('表单提交后仅展示本次模拟结果，关闭后打开另一行没有残留', async () => {
  const machine = {
    ...app,
    clientType: 'confidential',
    allowClientCredentialsFlow: true,
  };
  api.generate.mockResolvedValue({
    accessToken: 'test-display-only',
    tokenType: 'example',
    expiresInSeconds: 60,
    grantedScopes: [],
  });
  await show(full, [machine, { ...machine, id: 'row-b', clientId: 'Console' }]);
  async function open(name: string) {
    fireEvent.click(screen.getByRole('button', { name: `更多操作 ${name}` }));
    fireEvent.click(
      await screen.findByRole('menuitem', { name: '生成 Access Token' }),
    );
    return screen.findByPlaceholderText(/请输入该应用/);
  }
  fireEvent.change(await open('Portal'), { target: { value: 'demo-input' } });
  fireEvent.submit(
    screen
      .getByPlaceholderText(/请输入该应用/)
      .closest('form') as HTMLFormElement,
  );
  const value = await screen.findByText('test-display-only');
  expect(api.generate).toHaveBeenCalledExactlyOnceWith(
    'row-a',
    expect.objectContaining({ clientSecret: 'demo-input' }),
  );
  expect(screen.queryByPlaceholderText(/请输入该应用/)).toBeNull();
  fireEvent.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: /close|关闭/i,
    }),
  );
  await waitFor(() => expect(value).not.toBeInTheDocument());
  expect(await open('Console')).toHaveValue('');
  expect(screen.queryByText('test-display-only')).toBeNull();
});
