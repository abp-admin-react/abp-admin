import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { beforeEach, expect, it, vi } from 'vitest';
import {
  confirmEmail,
  getMyProfile,
  getTwoFactorStatus,
  updateMyProfile,
} from '@/abp/account';
import AccountCenter from './index';

const setInitialState = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({
  useModel: () => ({ initialState: { settingValues: {} }, setInitialState }),
}));
vi.mock('@/abp/account', () => ({
  confirmEmail: vi.fn(),
  getMyProfile: vi.fn(),
  getTwoFactorStatus: vi.fn(),
  updateMyProfile: vi.fn(),
}));
vi.mock('./AvatarUpload', () => ({ default: () => null }));
vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: React.PropsWithChildren) => children,
  ProCard: ({
    tabs,
  }: {
    tabs: { items: { key: string; children: React.ReactNode }[] };
  }) => tabs.items.find((item) => item.key === 'profile')?.children,
}));

const user = {
  userName: 'legacy@example.test',
  email: 'profile@example.test',
  name: '甲',
  surname: '李',
  concurrencyStamp: 'before',
};

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(getMyProfile).mockResolvedValue(user);
  vi.mocked(getTwoFactorStatus).mockResolvedValue({ emailConfirmed: true });
});

async function renderPage() {
  render(
    <ConfigProvider locale={zhCN}>
      <App>
        <AccountCenter />
      </App>
    </ConfigProvider>,
  );
  await screen.findByDisplayValue(user.email);
}

function saveProfile() {
  fireEvent.click(screen.getByRole('button', { name: '保存资料' }));
}

it('同页确认邮箱后保留资料草稿，并使用新的并发戳保存', async () => {
  vi.mocked(getTwoFactorStatus).mockResolvedValue({ emailConfirmed: false });
  vi.mocked(confirmEmail).mockImplementation(async () => {
    vi.mocked(getMyProfile).mockResolvedValue({
      ...user,
      concurrencyStamp: 'confirmed',
    });
    vi.mocked(getTwoFactorStatus).mockResolvedValue({ emailConfirmed: true });
  });
  vi.mocked(updateMyProfile).mockResolvedValue({ ...user, name: '乙' });
  await renderPage();

  const name = screen.getByLabelText('名');
  fireEvent.change(name, { target: { value: '乙' } });
  fireEvent.change(await screen.findByPlaceholderText('6 位确认码'), {
    target: { value: '123456' },
  });
  fireEvent.click(screen.getByRole('button', { name: /^确\s*认$/ }));
  await screen.findByText('已确认', { exact: true });

  expect(name).toHaveValue('乙');
  saveProfile();
  await waitFor(() => expect(updateMyProfile).toHaveBeenCalledTimes(1));
  expect(vi.mocked(updateMyProfile).mock.calls[0][0]).toMatchObject({
    name: '乙',
    concurrencyStamp: 'confirmed',
  });
});

it.each(['读取时', '提交时'])('%s发现冲突后可载入最新资料', async (phase) => {
  await renderPage();
  const latest = {
    ...user,
    name: '丙',
    surname: undefined,
    concurrencyStamp: 'changed',
  };
  const name = screen.getByLabelText('名');
  fireEvent.change(name, { target: { value: '乙' } });
  if (phase === '读取时') {
    vi.mocked(getMyProfile).mockResolvedValue(latest);
  } else {
    vi.mocked(updateMyProfile).mockImplementationOnce(async () => {
      vi.mocked(getMyProfile).mockResolvedValue(latest);
      throw Object.assign(new Error('Profile changed'), {
        response: { status: 409 },
      });
    });
  }

  saveProfile();
  const reload = await screen.findByRole('button', { name: '载入最新资料' });
  expect(name).toHaveValue('乙');
  const attemptedWrites = phase === '读取时' ? 0 : 1;
  expect(updateMyProfile).toHaveBeenCalledTimes(attemptedWrites);

  fireEvent.click(reload);
  await waitFor(() => expect(name).toHaveValue('丙'));
  expect(screen.getByLabelText('姓')).toHaveValue('');
  const reset = screen.getByRole('button', { name: /^重\s*置$/ });
  fireEvent.click(reset);
  expect(screen.getByLabelText('名')).toHaveValue('丙');
  expect(updateMyProfile).toHaveBeenCalledTimes(attemptedWrites);

  vi.mocked(updateMyProfile).mockResolvedValue({ ...latest, name: '丁' });
  fireEvent.change(screen.getByLabelText('名'), { target: { value: '丁' } });
  saveProfile();
  await waitFor(() =>
    expect(updateMyProfile).toHaveBeenCalledTimes(attemptedWrites + 1),
  );
  expect(vi.mocked(updateMyProfile).mock.lastCall?.[0]).toMatchObject({
    name: '丁',
    concurrencyStamp: 'changed',
  });
});
