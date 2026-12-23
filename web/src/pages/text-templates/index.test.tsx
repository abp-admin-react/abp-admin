import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import { beforeEach, expect, it, vi } from 'vitest';
import TextTemplatesPage from './index';

const api = vi.hoisted(() => ({
  access: vi.fn(),
  content: vi.fn(),
  restore: vi.fn(),
  save: vi.fn(),
  list: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  useAccess: api.access,
  useModel: () => ({
    initialState: { currentTenant: { id: 'demo', name: '示范店' } },
  }),
}));
vi.mock('@/abp/localizationAdmin', () => ({
  getEnabledLanguages: async () => [{ cultureName: 'en', displayName: '英文' }],
}));
vi.mock('@/abp/textTemplates', () => ({
  getTextTemplateContent: api.content,
  queryTextTemplates: api.list,
  updateTextTemplate: api.save,
  restoreTextTemplate: api.restore,
}));

const template = {
  name: 'ResetPassword',
  displayName: '密码重置链接',
  isSandboxed: true,
};
beforeEach(() => {
  vi.clearAllMocks();
  api.access.mockReturnValue({ canUpdateTextTemplates: true });
  api.content.mockImplementation(async (_name, cultureName) => ({
    ...template,
    content: cultureName ? 'English' : '默认文字',
    cultureName,
  }));
  api.list.mockResolvedValue({ items: [template], totalCount: 1 });
});
async function openTemplate() {
  render(
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        <TextTemplatesPage />
      </App>
    </ConfigProvider>,
  );
  fireEvent.click(
    await screen.findByRole('button', { name: /编\s*辑|查\s*看/ }),
  );
  return screen.findByDisplayValue('默认文字');
}

it('关闭和换语言均可保留未保存内容，未改动时直接退出', async () => {
  const input = await openTemplate();
  fireEvent.change(input, { target: { value: '未提交的内容' } });
  fireEvent.click(screen.getByText(/关\s*闭/));
  fireEvent.click(await screen.findByRole('button', { name: '继续编辑' }));
  expect(input).toHaveValue('未提交的内容');
  fireEvent.mouseDown(screen.getByRole('combobox', { name: '语言' }));
  fireEvent.click(await screen.findByText('英文'));
  const discard = await screen.findByRole('button', { name: '放弃修改' });
  expect(api.content).toHaveBeenCalledTimes(1);
  fireEvent.click(discard);
  await screen.findByDisplayValue('English');
  expect(api.content).toHaveBeenLastCalledWith('ResetPassword', 'en');
  fireEvent.click(screen.getByText(/关\s*闭/));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(api.save).not.toHaveBeenCalled();
  expect(api.restore).not.toHaveBeenCalled();
});

it.each([undefined, 'en'])(
  '明确租户和恢复范围并按选中语言提交 %s',
  async (cultureName) => {
    await openTemplate();
    if (cultureName) {
      fireEvent.mouseDown(screen.getByRole('combobox', { name: '语言' }));
      fireEvent.click(await screen.findByText('英文'));
      await screen.findByDisplayValue('English');
    }
    const scope = cultureName ? '英文' : '全部语言';
    fireEvent.click(screen.getByText('恢复系统默认内容'));
    fireEvent.click(screen.getByRole('button', { name: `恢复${scope}` }));
    const confirm = await screen.findByText(/租户「示范店」将移除/);
    const dialog = within(confirm.closest('[role="dialog"]') as HTMLElement);
    expect(confirm.closest('[role="dialog"]')).toHaveTextContent(
      `恢复「密码重置链接」的${scope}？`,
    );
    expect(confirm).toHaveTextContent(
      cultureName ? '其他语言保持不变' : '默认内容及所有语言',
    );
    expect(api.restore).not.toHaveBeenCalled();
    fireEvent.click(dialog.getByRole('button', { name: `恢复${scope}` }));
    await waitFor(() =>
      expect(api.restore).toHaveBeenCalledExactlyOnceWith({
        name: template.name,
        cultureName,
      }),
    );
  },
);

it('只读人员可查内容但没有保存或恢复入口', async () => {
  api.access.mockReturnValue({});
  expect(await openTemplate()).toHaveAttribute('readonly');
  expect(screen.queryByText(/恢复系统默认内容|保\s*存/)).toBeNull();
});
