import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import { expect, it, vi } from 'vitest';
import { ListHistoryProvider } from '@/components/table/listHistory';
import LanguageTextsPage from './texts';

const api = vi.hoisted(() => ({
  access: vi.fn(),
  enabled: vi.fn(),
  list: vi.fn(),
  save: vi.fn(),
  restore: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  useSearchParams: () => [new URLSearchParams(location.search), vi.fn()],
  useAccess: api.access,
}));
vi.mock('@/abp/localizationAdmin', () => ({
  getEnabledLanguages: api.enabled,
  getLanguageTextResourceNames: async () => ({ items: ['Portal'] }),
  queryLanguageTexts: api.list,
  updateLanguageText: api.save,
  restoreLanguageText: api.restore,
}));

it('翻译弹窗随权限收回而结束，重新授权不会显示上次的未提交内容', async () => {
  api.enabled.mockResolvedValue([
    { cultureName: 'zh-Hans', displayName: '中文' },
  ]);
  api.access.mockReturnValue({ canEditLanguageTexts: true });
  api.list.mockResolvedValue({
    items: [
      {
        resourceName: 'Portal',
        cultureName: 'zh-Hans',
        name: 'Title',
        baseValue: 'Title',
        value: '标题',
      },
    ],
    totalCount: 1,
  });
  const page = () => (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        <LanguageTextsPage />
      </App>
    </ConfigProvider>
  );
  const view = render(page());
  fireEvent.click(await screen.findByRole('button', { name: /编\s*辑/ }));
  const input = screen.getByDisplayValue('标题');
  fireEvent.change(input, { target: { value: '尚未保存' } });
  await waitFor(() =>
    expect(screen.getByRole('button', { name: /保\s*存/ })).toBeVisible(),
  );
  api.access.mockReturnValue({});
  view.rerender(page());
  await waitFor(() =>
    expect(screen.queryByDisplayValue('尚未保存')).toBeNull(),
  );
  expect(screen.queryByRole('button', { name: /保\s*存/ })).toBeNull();
  api.access.mockReturnValue({ canEditLanguageTexts: true });
  view.rerender(page());
  fireEvent.click(screen.getByRole('button', { name: /编\s*辑/ }));
  await waitFor(() => expect(screen.getByDisplayValue('标题')).toBeVisible());
  expect(api.save).not.toHaveBeenCalled();
  expect(api.list).toHaveBeenCalledOnce();
  expect(api.list.mock.calls[0][0]).toEqual({
    cultureName: 'zh-Hans',
    baseCultureName: 'zh-Hans',
    onlyEmpty: false,
  });
});

it('异步确定语言后一次恢复查询，不同翻译范围各自记忆', async () => {
  api.access.mockReturnValue({});
  api.enabled.mockResolvedValue([
    { cultureName: 'zh-Hans', displayName: '中文' },
  ]);
  api.list.mockClear().mockImplementation(async ({ onlyEmpty }, input) => ({
    items: [
      {
        resourceName: 'Portal',
        cultureName: 'zh-Hans',
        name: 'Title',
        baseValue: 'Title',
        value: `${onlyEmpty ? '缺失' : '全部'}-${input.keyword ?? '初始'}`,
      },
    ],
    totalCount: 1,
  }));
  const page = (version: number) => (
    <ListHistoryProvider>
      <ConfigProvider theme={{ token: { motion: false } }}>
        <App>
          <LanguageTextsPage key={version} />
        </App>
      </ConfigProvider>
    </ListHistoryProvider>
  );
  const view = render(page(1));
  await screen.findByText('全部-初始');
  const input = screen.getByLabelText('搜索语言文本');
  fireEvent.change(input, { target: { value: '标题' } });
  fireEvent.keyDown(input, { key: 'Enter', keyCode: 13 });
  await screen.findByText('全部-标题');
  fireEvent.click(screen.getByRole('columnheader', { name: /文本键/ }));
  await waitFor(() =>
    expect(api.list.mock.lastCall?.[1].sort).toEqual([
      { field: 'name', direction: 'asc' },
    ]),
  );
  const saved = api.list.mock.lastCall?.[1];
  fireEvent.click(screen.getByLabelText('只显示空值'));
  await screen.findByText('缺失-初始');
  expect(screen.getByLabelText('搜索语言文本')).toHaveValue('');
  expect(api.list.mock.lastCall?.[1].sort).toEqual([]);
  fireEvent.click(screen.getByLabelText('只显示空值'));
  await screen.findByText('全部-标题');
  expect(api.list.mock.lastCall?.[1]).toEqual(saved);
  api.list.mockClear();
  view.rerender(page(2));
  await screen.findByText('全部-标题');
  expect(screen.getByLabelText('搜索语言文本')).toHaveValue('标题');
  expect(api.list).toHaveBeenCalledOnce();
  expect(api.list.mock.calls[0][1]).toEqual(saved);
});

it('没有启用语言时给出持续提示，不发送无效的文本请求', async () => {
  api.access.mockReturnValue({});
  api.enabled.mockResolvedValue([]);
  api.list.mockClear();
  render(
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        <LanguageTextsPage />
      </App>
    </ConfigProvider>,
  );
  expect(await screen.findByText('没有可用的语言')).toBeVisible();
  expect(api.list).not.toHaveBeenCalled();
});

it('从语言行进入只请求所选目标，已停用的目标不误选其他语言', async () => {
  api.enabled.mockResolvedValue([
    { cultureName: 'en', displayName: 'English' },
    { cultureName: 'zh-Hans', displayName: '中文' },
  ]);
  api.access.mockReturnValue({});
  api.list.mockClear().mockResolvedValue({ items: [], totalCount: 0 });
  history.replaceState({}, '', '?culture=en');
  try {
    const view = render(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <App>
          <LanguageTextsPage />
        </App>
      </ConfigProvider>,
    );
    await waitFor(() => expect(api.list).toHaveBeenCalledTimes(1));
    expect(api.list.mock.calls[0][0]).toEqual({
      cultureName: 'en',
      baseCultureName: 'zh-Hans',
      onlyEmpty: false,
    });
    history.replaceState({}, '', '?culture=retired');
    view.rerender(
      <ConfigProvider theme={{ token: { motion: false } }}>
        <App>
          <LanguageTextsPage />
        </App>
      </ConfigProvider>,
    );
    expect(await screen.findByText('目标语言未启用，请重新选择')).toBeVisible();
    expect(api.list).toHaveBeenCalledTimes(1);
  } finally {
    history.replaceState({}, '', '/');
  }
});

it('新语言加载期间不再展示上个语言未提交的修改或保存按钮', async () => {
  api.enabled.mockResolvedValue([
    { cultureName: 'zh-Hans', displayName: '中文' },
    { cultureName: 'en', displayName: '英文' },
    { cultureName: 'fr', displayName: '法文' },
  ]);
  api.access.mockReturnValue({ canEditLanguageTexts: true });
  api.list
    .mockResolvedValueOnce({
      items: [
        {
          resourceName: 'Portal',
          cultureName: 'en',
          name: 'Greeting',
          baseValue: '问候',
          value: 'Hello',
        },
      ],
      totalCount: 1,
    })
    .mockImplementation(() => new Promise(() => {}));
  render(
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        <LanguageTextsPage />
      </App>
    </ConfigProvider>,
  );
  fireEvent.click(await screen.findByRole('button', { name: /编\s*辑/ }));
  fireEvent.change(screen.getByDisplayValue('Hello'), {
    target: { value: 'old draft' },
  });
  await waitFor(() =>
    expect(screen.getByText('原文（zh-Hans）')).toBeVisible(),
  );
  expect(screen.getByLabelText('译文（en）')).toHaveValue('old draft');
  fireEvent.click(screen.getByRole('button', { name: /取\s*消/ }));
  fireEvent.click(await screen.findByRole('button', { name: '继续编辑' }));
  await waitFor(() =>
    expect(screen.getByDisplayValue('old draft')).toBeVisible(),
  );
  fireEvent.click(screen.getByRole('button', { name: /取\s*消/ }));
  fireEvent.click(await screen.findByRole('button', { name: '放弃修改' }));
  await waitFor(() =>
    expect(screen.queryByDisplayValue('old draft')).toBeNull(),
  );
  fireEvent.mouseDown(screen.getByRole('combobox', { name: '目标语言' }));
  fireEvent.click(await screen.findByText('法文'));
  await waitFor(() =>
    expect(api.list.mock.lastCall?.[0].cultureName).toBe('fr'),
  );
  expect(screen.queryByDisplayValue('old draft')).toBeNull();
  expect(screen.queryByText('Hello')).toBeNull();
  expect(screen.queryByRole('button', { name: /保\s*存/ })).toBeNull();
  expect(api.save).not.toHaveBeenCalled();
});

const text = {
  resourceName: 'Portal',
  cultureName: 'zh-Hans',
  name: 'Welcome',
};

async function openDraft(
  fields: Partial<typeof text> & { isOverridden?: boolean } = {},
) {
  vi.clearAllMocks();
  api.enabled.mockResolvedValue([
    { cultureName: 'zh-Hans', displayName: '中文' },
  ]);
  api.access.mockReturnValue({ canEditLanguageTexts: true });
  api.list.mockResolvedValue({
    items: [{ ...text, value: '欢迎', isOverridden: true, ...fields }],
    totalCount: 1,
  });
  render(
    <ConfigProvider theme={{ token: { motion: false } }}>
      <App>
        <LanguageTextsPage />
      </App>
    </ConfigProvider>,
  );
  fireEvent.click(await screen.findByRole('button', { name: /编\s*辑/ }));
  fireEvent.change(screen.getByDisplayValue('欢迎'), {
    target: { value: '欢迎使用' },
  });
}

it('写入期间连点保存只提交一次当前语言和文本键', async () => {
  await openDraft();
  const { promise, resolve } = Promise.withResolvers<void>();
  api.save.mockReturnValueOnce(promise);
  const submit = screen.getByRole('button', { name: /保\s*存/ });
  fireEvent.click(submit);
  fireEvent.click(submit);
  expect(api.save).toHaveBeenCalledExactlyOnceWith({
    resourceName: 'Portal',
    cultureName: 'zh-Hans',
    name: 'Welcome',
    value: '欢迎使用',
  });
  resolve();
  await waitFor(() =>
    expect(screen.queryByRole('button', { name: /保\s*存/ })).toBeNull(),
  );
});

async function confirmRestore() {
  fireEvent.click(screen.getByRole('button', { name: '恢复默认' }));
  const warning = await screen.findByText(/将删除当前层级对此语言的覆盖值/);
  const dialog = warning.closest<HTMLElement>(
    '[role="dialog"], [role="alertdialog"]',
  );
  if (!dialog) throw new Error('恢复确认弹窗未打开');
  fireEvent.click(within(dialog).getByRole('button', { name: '恢复默认' }));
}

it('恢复只提交当前覆盖键，不把尚未保存的译文写回', async () => {
  await openDraft();
  await confirmRestore();
  await waitFor(() => expect(api.list).toHaveBeenCalledTimes(2));
  expect(api.restore).toHaveBeenCalledExactlyOnceWith(text);
  expect(api.save).not.toHaveBeenCalled();
  expect(screen.queryByDisplayValue('欢迎使用')).toBeNull();
});

it('没有覆盖值的文本不能执行恢复', async () => {
  await openDraft({ isOverridden: false });
  expect(screen.queryByRole('button', { name: '恢复默认' })).toBeNull();
  expect(screen.getByRole('button', { name: /保\s*存/ })).toBeEnabled();
});

it.each([{ name: '' }, { resourceName: '' }, { cultureName: 'en' }])(
  '文本键不全或目标不符时拒绝保存 %j',
  async (fields) => {
    await openDraft(fields);
    fireEvent.click(screen.getByRole('button', { name: /保\s*存/ }));
    expect(api.save).not.toHaveBeenCalled();
    expect(screen.getByDisplayValue('欢迎使用')).toBeEnabled();
  },
);

it('错误语种的覆盖值不能恢复', async () => {
  await openDraft({ cultureName: 'fr' });
  await confirmRestore();
  await waitFor(() =>
    expect(screen.queryByText(/将删除当前层级对此语言的覆盖值/)).toBeNull(),
  );
  expect(api.restore).not.toHaveBeenCalled();
  expect(screen.getByDisplayValue('欢迎使用')).toBeEnabled();
});

it.each(['保存', '恢复'])('%s失败后保留草稿并显示对应错误', async (action) => {
  await openDraft();
  if (action === '保存') {
    api.save.mockRejectedValueOnce(new Error());
    fireEvent.click(screen.getByRole('button', { name: /保\s*存/ }));
  } else {
    api.restore.mockRejectedValueOnce(new Error());
    await confirmRestore();
  }
  expect(await screen.findByText(`${action}失败`)).toBeInTheDocument();
  expect(screen.getByDisplayValue('欢迎使用')).toBeEnabled();
  expect(api.list).toHaveBeenCalledOnce();
});
