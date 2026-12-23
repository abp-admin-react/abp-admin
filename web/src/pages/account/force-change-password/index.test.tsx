import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import { beforeEach, expect, it, vi } from 'vitest';
import { type AppInitialState, innerProvider, request } from '@/app';
import ForceChangePassword from './index';

const mocks = vi.hoisted(() => ({
  model: vi.fn(),
  replace: vi.fn(),
  status: vi.fn(),
  change: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  useModel: mocks.model,
  history: { replace: mocks.replace },
}));
vi.mock('@/abp/identity', () => ({ getCurrentAccountStatus: mocks.status }));
vi.mock('@/abp/account', () => ({ changeMyPassword: mocks.change }));
vi.mock('@ant-design/pro-components', () => ({
  PageContainer: ({ children }: React.PropsWithChildren) => children,
}));

function mountPasswordForm() {
  const fetchUserInfo = vi.fn();
  let state: AppInitialState = {
    sessionGeneration: 1,
    currentUser: { userid: 'user-a' },
    fetchUserInfo,
  };
  const setInitialState = vi.fn(
    (update: (previous: AppInitialState) => AppInitialState) => {
      state = update(state);
    },
  );
  mocks.model.mockImplementation(() => ({
    initialState: state,
    setInitialState,
  }));
  const page = () => (
    <ConfigProvider prefixCls="password">
      <App>{innerProvider(<ForceChangePassword />)}</App>
    </ConfigProvider>
  );
  const view = render(page());
  function submit(confirmPassword = 'new-pass') {
    fireEvent.change(screen.getByLabelText('当前密码'), {
      target: { value: 'old-pass' },
    });
    fireEvent.change(screen.getByLabelText('新密码', { exact: true }), {
      target: { value: 'new-pass' },
    });
    fireEvent.change(screen.getByLabelText('确认新密码'), {
      target: { value: confirmPassword },
    });
    fireEvent.click(screen.getByRole('button', { name: '确认修改' }));
  }
  return {
    submit,
    fetchUserInfo,
    setInitialState,
    getState: () => state,
    replaceSession: () => {
      state = { ...state, sessionGeneration: 2 };
      view.rerender(page());
    },
  };
}

beforeEach(() => {
  vi.resetAllMocks();
  mocks.status.mockResolvedValue({ shouldChangePassword: true });
  mocks.change.mockResolvedValue(undefined);
});

it('refreshes the user once after a successful password change', async () => {
  const page = mountPasswordForm();
  page.fetchUserInfo.mockResolvedValue({ userid: 'user-a', name: 'Current' });
  page.submit();
  expect(
    (await screen.findByText('密码修改成功')).closest(
      '.password-message-notice',
    ),
  ).toBeTruthy();
  expect(page.fetchUserInfo).toHaveBeenCalledOnce();
  await waitFor(() =>
    expect(mocks.replace).toHaveBeenCalledExactlyOnceWith('/'),
  );
  expect(page.getState().currentUser?.name).toBe('Current');
  expect(mocks.change).toHaveBeenCalledExactlyOnceWith(
    { currentPassword: 'old-pass', newPassword: 'new-pass' },
    expect.any(AbortSignal),
  );
});

it('discards the old password page refresh after the same account starts a new session', async () => {
  const page = mountPasswordForm();
  const pending = Promise.withResolvers<AppInitialState['currentUser']>();
  page.fetchUserInfo.mockReturnValue(pending.promise);
  page.submit();
  await waitFor(() => expect(page.fetchUserInfo).toHaveBeenCalledOnce());
  const signal: AbortSignal = mocks.change.mock.lastCall?.[1];
  page.replaceSession();
  expect(signal.aborted).toBe(true);
  expect(screen.getByLabelText('当前密码')).toHaveValue('');
  await act(async () =>
    pending.resolve({ userid: 'user-a', name: 'Old session' }),
  );
  expect(screen.queryByText('密码修改成功')).toBeNull();
  expect(page.setInitialState).not.toHaveBeenCalled();
  expect(mocks.replace).not.toHaveBeenCalled();
});

it('确认密码不一致时仅在表单内报错，修改新密码后自动复核', async () => {
  const page = mountPasswordForm();
  page.submit('another-password');
  await waitFor(() =>
    expect(screen.getByText('两次输入的密码不一致')).toBeVisible(),
  );
  expect(mocks.change).not.toHaveBeenCalled();
  expect(document.querySelector('.password-message-notice')).toBeNull();
  fireEvent.change(screen.getByLabelText('新密码', { exact: true }), {
    target: { value: 'another-password' },
  });
  await waitFor(() =>
    expect(screen.queryByText('两次输入的密码不一致')).toBeNull(),
  );
});

it('改密的 404 由页面给出一次上下文提示，失败时留在表单', async () => {
  mocks.change.mockRejectedValue({ response: { status: 404, data: {} } });
  const page = mountPasswordForm();
  page.submit();
  const warning = await screen.findByText('密码修改失败');
  expect(warning.closest('.password-message-notice')).toBeTruthy();
  expect(page.fetchUserInfo).not.toHaveBeenCalled();
  expect(mocks.replace).not.toHaveBeenCalled();
  expect(screen.getByRole('button', { name: '确认修改' })).toBeEnabled();
});

it('普通改密错误只显示一次全局通知，不再叠加页面提示', async () => {
  const reason = '新密码不符合规则';
  const error = Object.assign(new Error('Bad request'), {
    response: { status: 400, data: { error: { message: reason } } },
  });
  mocks.change.mockImplementationOnce(async () => {
    request.errorConfig?.errorHandler?.(error, {});
    throw error;
  });
  const page = mountPasswordForm();
  page.submit();
  const notice = await screen.findByText(reason);
  expect(notice.closest('.password-notification-notice')).toBeTruthy();
  expect(screen.getAllByText(reason)).toHaveLength(1);
  expect(document.querySelector('.password-message-notice')).toBeNull();
  expect(page.fetchUserInfo).not.toHaveBeenCalled();
  expect(mocks.replace).not.toHaveBeenCalled();
});
