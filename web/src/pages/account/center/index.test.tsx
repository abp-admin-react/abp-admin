import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { beforeEach, expect, it, vi } from 'vitest';
import {
  confirmEmail,
  getMyProfile,
  getTwoFactorStatus,
  updateMyProfile,
} from '@/abp/account';
import { getLoginMethods, queryPasskeys } from '@/abp/accountSecurity';
import type { AppInitialState } from '@/app';
import AccountCenter from './index';

const { setInitialState, useModel } = vi.hoisted(() => ({
  setInitialState: vi.fn(),
  useModel: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  useModel,
}));
vi.mock('@/abp/account', () => ({
  confirmEmail: vi.fn(),
  getMyProfile: vi.fn(),
  getTwoFactorStatus: vi.fn(),
  updateMyProfile: vi.fn(),
}));
vi.mock('@/abp/accountSecurity', () => ({
  getLoginMethods: vi.fn(),
  queryPasskeys: vi.fn(),
}));
vi.mock('./AvatarUpload', () => ({ default: () => null }));
vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: React.PropsWithChildren) => children,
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
  useModel.mockImplementation(() => ({
    initialState: { currentUser: { userid: 'mine' }, sessionGeneration: 1 },
    setInitialState,
  }));
  vi.mocked(getMyProfile).mockResolvedValue(user);
  vi.mocked(getTwoFactorStatus).mockResolvedValue({ emailConfirmed: true });
});

async function renderPage() {
  const page = () => (
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <App>
        <AccountCenter />
      </App>
    </ConfigProvider>
  );
  const view = render(page());
  await screen.findByDisplayValue(user.email);
  return () => view.rerender(page());
}

function saveProfile() {
  fireEvent.click(screen.getByRole('button', { name: '保存资料' }));
}

it('更换昵称保留原登录名和姓名，下一次保存仍使用当前并发戳', async () => {
  const saved = {
    ...user,
    extraProperties: { Nickname: '同名' },
    concurrencyStamp: 'after',
  };
  vi.mocked(updateMyProfile).mockResolvedValue(saved);
  await renderPage();

  const input = screen.getByLabelText('昵称');
  expect(input).toHaveValue('');
  fireEvent.change(input, { target: { value: '同名' } });
  saveProfile();
  await waitFor(() => expect(updateMyProfile).toHaveBeenCalledTimes(1));
  expect(updateMyProfile).toHaveBeenLastCalledWith(
    expect.objectContaining({
      ...user,
      extraProperties: { Nickname: '同名' },
    }),
    expect.any(Function),
    expect.any(AbortSignal),
  );
  await waitFor(() => expect(setInitialState).toHaveBeenCalledTimes(1));
  expect(
    setInitialState.mock.calls[0][0]({
      currentUser: { userid: 'mine' },
      sessionGeneration: 1,
    }).currentUser,
  ).toMatchObject({ userid: 'mine', userName: user.userName, name: '同名' });
  vi.mocked(getMyProfile).mockResolvedValue(saved);
  fireEvent.change(screen.getByLabelText('名'), { target: { value: '乙' } });
  saveProfile();
  await waitFor(() => expect(updateMyProfile).toHaveBeenCalledTimes(2));
  expect(vi.mocked(updateMyProfile).mock.calls[1][0]).toMatchObject({
    userName: user.userName,
    name: '乙',
    concurrencyStamp: 'after',
  });
  expect(vi.mocked(updateMyProfile).mock.calls[1][0]).not.toHaveProperty(
    'extraProperties',
  );
});

it('登录会话替换时取消旧资料保存，不把回包中的昵称显示到新会话', async () => {
  const pending = Promise.withResolvers<typeof user>();
  vi.mocked(updateMyProfile).mockReturnValue(pending.promise);
  let initialState: AppInitialState = {
    currentUser: { userid: 'mine' },
    sessionGeneration: 1,
  };
  useModel.mockImplementation(() => ({ initialState, setInitialState }));
  const rerender = await renderPage();
  fireEvent.change(screen.getByLabelText('名'), {
    target: { value: '旧草稿' },
  });
  saveProfile();
  await waitFor(() => expect(updateMyProfile).toHaveBeenCalledTimes(1));
  const signal = vi.mocked(updateMyProfile).mock.lastCall?.[2];
  expect(signal?.aborted).toBe(false);

  initialState = { ...initialState, sessionGeneration: 2 };
  rerender();
  await waitFor(() => expect(signal?.aborted).toBe(true));
  await act(async () => pending.resolve({ ...user, name: '旧草稿' }));
  expect(setInitialState).not.toHaveBeenCalled();
  expect(screen.queryByDisplayValue('旧草稿')).not.toBeInTheDocument();
});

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

it('切换到安全页才请求状态，具体方式只在展开后读取，联系方式可以直接定位', async () => {
  vi.mocked(getLoginMethods).mockResolvedValue({
    hasPassword: true,
    hasConfirmedContact: false,
    twoFactorEnabled: false,
    authenticatorEnabled: false,
    externalLoginCount: 2,
    passkeyCount: 1,
  });
  vi.mocked(queryPasskeys).mockResolvedValue({ items: [], totalCount: 0 });
  await renderPage();
  expect(getLoginMethods).not.toHaveBeenCalled();
  expect(screen.queryByRole('tab', { name: '修改密码' })).toBeNull();
  expect(screen.queryByRole('tab', { name: '账号关联' })).toBeNull();
  fireEvent.click(screen.getByRole('tab', { name: '登录与安全' }));
  expect(await screen.findByText('已关联 2 个')).toBeVisible();
  expect(screen.getByText('已添加 1 个')).toBeVisible();
  expect(queryPasskeys).not.toHaveBeenCalled();
  fireEvent.click(screen.getByText('通行密钥'));
  await waitFor(() => expect(queryPasskeys).toHaveBeenCalledOnce());
  fireEvent.click(screen.getByRole('button', { name: '确认联系方式' }));
  await waitFor(() =>
    expect(screen.getByRole('region', { name: '确认联系方式' })).toHaveFocus(),
  );
  expect(screen.getByRole('tab', { name: '个人资料' })).toHaveAttribute(
    'aria-selected',
    'true',
  );
});

it.each([true, false])(
  '本人登录时可查看会员关联，内置账号 %s 的切换入口遵守限制',
  async (isBuiltIn) => {
    useModel.mockReturnValue({
      initialState: {
        currentUser: {
          userid: 'mine',
          employeeSession: { direct: true, isBuiltIn },
        },
      },
      setInitialState,
    });
    await renderPage();
    fireEvent.click(screen.getByRole('tab', { name: '账号关联' }));
    expect(await screen.findByText('关联本人会员')).toBeVisible();
    expect(!!screen.queryByText('切换员工账号')).toBe(!isBuiltIn);
    expect(screen.queryByLabelText('一次性关联码')).toBeNull();
  },
);
