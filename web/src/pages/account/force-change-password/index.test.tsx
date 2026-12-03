import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { message } from 'antd';
import { beforeEach, expect, it, vi } from 'vitest';
import type { AppInitialState } from '@/app';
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
  const view = render(<ForceChangePassword />);
  async function submit() {
    fireEvent.change(screen.getByLabelText('当前密码'), {
      target: { value: 'old-pass' },
    });
    fireEvent.change(screen.getByLabelText('新密码', { exact: true }), {
      target: { value: 'new-pass' },
    });
    fireEvent.change(screen.getByLabelText('确认新密码'), {
      target: { value: 'new-pass' },
    });
    fireEvent.click(screen.getByRole('button', { name: '确认修改' }));
    await waitFor(() => expect(fetchUserInfo).toHaveBeenCalledTimes(1));
  }
  return {
    submit,
    fetchUserInfo,
    setInitialState,
    getState: () => state,
    replaceSession: () => {
      state = { ...state, sessionGeneration: 2 };
      view.rerender(<ForceChangePassword />);
    },
  };
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.spyOn(message, 'success').mockImplementation(vi.fn());
  mocks.status.mockResolvedValue({ shouldChangePassword: true });
  mocks.change.mockResolvedValue(undefined);
});

it('refreshes the user once after a successful password change', async () => {
  const page = mountPasswordForm();
  page.fetchUserInfo.mockResolvedValue({ userid: 'user-a', name: 'Current' });
  await page.submit();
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
  await page.submit();
  const signal: AbortSignal = mocks.change.mock.lastCall?.[1];
  page.replaceSession();
  expect(signal.aborted).toBe(true);
  expect(screen.getByLabelText('当前密码')).toHaveValue('');
  await act(async () =>
    pending.resolve({ userid: 'user-a', name: 'Old session' }),
  );
  expect(page.setInitialState).not.toHaveBeenCalled();
  expect(mocks.replace).not.toHaveBeenCalled();
});
