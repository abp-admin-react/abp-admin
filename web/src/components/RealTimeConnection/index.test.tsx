import { act, cleanup, render } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import type { AppInitialState } from '@/app';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';
import RealTimeConnection from './index';

const mocks = vi.hoisted(() => ({
  read: vi.fn(),
  start: vi.fn(),
  stop: vi.fn(),
  restart: vi.fn(),
  subscribe: vi.fn(),
  remove: vi.fn(),
  invalidate: vi.fn(),
  detach: vi.fn(),
  offline: vi.fn(),
  replace: vi.fn(),
  session: vi.fn(),
  offSession: vi.fn(),
  snapshot: vi.fn(),
  tenant: vi.fn(),
}));
let availability: (up: boolean) => void;
let state: AppInitialState;
vi.mock('@umijs/max', () => ({
  history: { replace: mocks.replace },
  useModel: () => ({
    initialState: state,
    setInitialState: (update: (s: AppInitialState) => AppInitialState) => {
      state = update(state);
    },
  }),
}));
vi.mock('@/abp/tenant', () => ({ getTenantId: mocks.tenant }));
vi.mock('@/abp/oidc', () => ({
  onSessionChanged: mocks.session,
  getAccessTokenSnapshot: mocks.snapshot,
}));
vi.mock('@/abp/config', () => ({ getApplicationConfiguration: mocks.read }));
vi.mock('@/queryClient', () => ({
  queryClient: {
    removeQueries: mocks.remove,
    invalidateQueries: mocks.invalidate,
  },
}));
vi.mock('@/components/NotificationBell/realTimeHandlers', () => ({
  notificationRealTimeHandlers: {},
}));
vi.mock('@/abp/signalr', () => ({
  startRealTime: mocks.start,
  stopRealTime: mocks.stop,
  restartRealTime: mocks.restart,
  isRealTimeAvailable: () => true,
  onRealTimeMessage: mocks.subscribe,
  onRealTimeAvailabilityChange: (callback: typeof availability) => {
    availability = callback;
    return mocks.offline;
  },
}));

function notify() {
  const [name, callback] = mocks.subscribe.mock.lastCall ?? [];
  expect(name).toBe('AccessChanged');
  callback();
}

function config(allowed = true, version = 'all', roles = ['reader']) {
  return {
    currentUser: { id: 'member', roles, isAuthenticated: true },
    auth: { grantedPolicies: { 'AbpIdentity.Users': allowed } },
    extraProperties: { dataScopeVersion: version },
  };
}

beforeEach(() => {
  vi.useFakeTimers();
  vi.resetAllMocks();
  state = {
    sessionGeneration: 1,
    currentUser: { userid: 'member', roles: ['reader'] },
    dataScopeVersion: 'all',
    grantedPolicies: config().auth.grantedPolicies,
  };
  mocks.start.mockResolvedValue(undefined);
  mocks.session.mockReturnValue(mocks.offSession);
  mocks.snapshot.mockResolvedValue({ userId: 'member' });
  mocks.tenant.mockReturnValue(undefined);
  mocks.subscribe.mockReturnValue(mocks.detach);
  mocks.read.mockResolvedValue(config());
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

it('仅刷新打开的员工列表，重连或切回页面时补查，不因同事调动重建会话', async () => {
  const refresh = vi.fn();
  function Directory() {
    useEmployeeDirectoryRefresh(refresh);
    return null;
  }
  render(<RealTimeConnection />);
  const page = render(<Directory />);
  await act(async () => {});
  const handlers = mocks.start.mock.calls[0][0];
  act(() => handlers.EmployeeDirectoryChanged());
  expect(refresh).toHaveBeenCalledOnce();
  expect(mocks.read).toHaveBeenCalledOnce();
  await act(async () => availability(true));
  expect(refresh).toHaveBeenCalledTimes(2);
  await act(async () => {
    document.dispatchEvent(new Event('visibilitychange'));
  });
  expect(refresh).toHaveBeenCalledTimes(3);
  expect(mocks.remove).not.toHaveBeenCalled();
  page.unmount();
  act(() => handlers.EmployeeDirectoryChanged());
  expect(refresh).toHaveBeenCalledTimes(3);
});

it('checks effective permissions on a push and ignores an older response', async () => {
  const { unmount } = render(<RealTimeConnection />);
  await act(async () => {});
  expect(mocks.subscribe).toHaveBeenCalledExactlyOnceWith(
    'AccessChanged',
    expect.any(Function),
  );
  expect(mocks.read).toHaveBeenCalledTimes(1);
  expect(mocks.remove).not.toHaveBeenCalled();
  const pending = Promise.withResolvers<ReturnType<typeof config>>();
  mocks.read
    .mockReturnValueOnce(pending.promise)
    .mockResolvedValueOnce(config(false));
  await act(async () => {
    notify();
    notify();
  });
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(false);
  expect(state.rolePermissionRevision).toBe(1);
  expect(mocks.restart).not.toHaveBeenCalled();
  await act(async () => pending.resolve(config()));
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(false);
  unmount();
  expect(mocks.detach).toHaveBeenCalledOnce();
  expect(mocks.offline).toHaveBeenCalledOnce();
  expect(mocks.offSession).toHaveBeenCalledOnce();
});

it.each(['account', 'tenant', 'storage'])(
  'retires the stale workspace on a confirmed %s switch in another tab',
  async (kind) => {
    render(<RealTimeConnection />);
    await act(async () => {});
    const other = config();
    if (kind === 'account') other.currentUser.id = 'other';
    if (kind === 'storage') mocks.tenant.mockReturnValue('other-tenant');
    mocks.read.mockResolvedValue({
      ...other,
      ...(kind === 'tenant' && { currentTenant: { id: 'other-tenant' } }),
    });
    await act(async () => mocks.session.mock.lastCall?.[0]());
    expect(mocks.replace).toHaveBeenCalledExactlyOnceWith(
      '/user/login?retry=1',
    );
    expect(mocks.stop).toHaveBeenCalledOnce();
    expect(mocks.remove).toHaveBeenCalledWith();
    expect(state.currentUser).toBeUndefined();
    expect(state.grantedPolicies).toEqual({});
  },
);

it.each([undefined, { userId: 'different' }])(
  '共享登录被删除或同租户已换人，断网时也退出原工作区 %j',
  async (credential) => {
    render(<RealTimeConnection />);
    await act(async () => {});
    mocks.snapshot.mockResolvedValue(credential);
    mocks.read.mockRejectedValue(new Error('offline'));
    await act(async () => mocks.session.mock.lastCall?.[0]());
    expect(mocks.replace).toHaveBeenCalledExactlyOnceWith(
      '/user/login?retry=1',
    );
    expect(state.currentUser).toBeUndefined();
    expect(mocks.remove).toHaveBeenCalledOnce();
  },
);

it('相同账号续期遇到短暂断网时保留工作区，恢复后再核验', async () => {
  render(<RealTimeConnection />);
  await act(async () => {});
  mocks.read
    .mockRejectedValueOnce(new Error('offline'))
    .mockResolvedValue(config(false));
  await act(async () => mocks.session.mock.lastCall?.[0]());
  expect(mocks.replace).not.toHaveBeenCalled();
  expect(state.currentUser?.userid).toBe('member');
  await act(async () => vi.advanceTimersByTimeAsync(30000));
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(false);
});

it('does not retire a replacement session on a delayed account mismatch', async () => {
  const pending = Promise.withResolvers<ReturnType<typeof config>>();
  mocks.read.mockReturnValueOnce(pending.promise);
  const view = render(<RealTimeConnection />);
  await act(async () => {});
  state = { ...state, sessionGeneration: 2 };
  view.rerender(<RealTimeConnection />);
  const other = config();
  other.currentUser.id = 'other';
  await act(async () => pending.resolve(other));
  expect(mocks.stop).not.toHaveBeenCalled();
  expect(mocks.replace).not.toHaveBeenCalled();
  expect(state.currentUser?.userid).toBe('member');
});

it('rechecks after reconnect and discards old data when only the data scope changes', async () => {
  render(<RealTimeConnection />);
  await act(async () => {});
  mocks.read.mockResolvedValue(config(true, 'self'));
  await act(async () => availability(true));
  expect(state.dataScopeVersion).toBe('self');
  expect(state.rolePermissionRevision).toBe(1);
  expect(mocks.remove).toHaveBeenCalledWith();
});

it('refreshes module availability on focus and never restores an earlier version', async () => {
  const modules = { version: 2, initialized: true, states: { Chain: false } };
  state.moduleAvailability = { ...modules, version: 1 };
  const view = render(<RealTimeConnection />);
  await act(async () => {});
  const next = { ...config(), extraProperties: { modules } };
  mocks.read.mockResolvedValue(next);
  await act(async () => {
    window.dispatchEvent(new Event('focus'));
  });
  expect(state.moduleAvailability).toEqual(modules);
  expect(mocks.invalidate).toHaveBeenCalledWith({ queryKey: ['workbench'] });
  expect(mocks.invalidate).toHaveBeenCalledWith({
    queryKey: ['module-management'],
  });
  expect(state.dataScopeVersion).toBe('all');
  view.rerender(<RealTimeConnection />);
  mocks.read.mockResolvedValue({
    ...next,
    extraProperties: { modules: { ...modules, version: 1 } },
  });
  await act(async () => notify());
  expect(state.moduleAvailability).toEqual(modules);
  expect(mocks.invalidate).toHaveBeenCalledTimes(2);
});

it.each(['anonymous', 'unauthorized'])(
  'clears the current page on a revoked %s session',
  async (kind) => {
    render(<RealTimeConnection />);
    await act(async () => {});
    if (kind === 'anonymous')
      mocks.read.mockResolvedValueOnce({
        currentUser: { isAuthenticated: false },
      });
    else mocks.read.mockRejectedValueOnce({ response: { status: 401 } });
    await act(async () => notify());
    expect(mocks.stop).toHaveBeenCalledOnce();
    expect(mocks.replace).toHaveBeenCalledWith('/user/login?retry=1');
    expect(state.currentUser).toBeUndefined();
    expect(state.grantedPolicies).toEqual({});
    expect(mocks.remove).toHaveBeenCalledWith();
  },
);

it('does not sign out a new session on a late authorization failure', async () => {
  const view = render(<RealTimeConnection />);
  await act(async () => {});
  const pending = Promise.withResolvers<ReturnType<typeof config>>();
  mocks.read.mockReturnValueOnce(pending.promise);
  await act(async () => notify());
  state = { ...state, sessionGeneration: 2 };
  view.rerender(<RealTimeConnection />);
  await act(async () => pending.reject({ response: { status: 401 } }));
  expect(mocks.replace).not.toHaveBeenCalled();
  expect(mocks.stop).not.toHaveBeenCalled();
  expect(state.currentUser?.userid).toBe('member');
});

it('recovers missed changes even while SignalR stays connected', async () => {
  render(<RealTimeConnection />);
  await act(async () => {});
  mocks.read.mockResolvedValue(config(true, 'self'));
  await act(async () => vi.advanceTimersByTimeAsync(300000));
  expect(state.dataScopeVersion).toBe('self');
  expect(mocks.remove).toHaveBeenCalledWith();
});

it('rechecks without SignalR and stops when the session disappears', async () => {
  state.signalrEnabled = false;
  const view = render(<RealTimeConnection />);
  mocks.read.mockResolvedValue(config(false));
  await act(async () => vi.advanceTimersByTimeAsync(30000));
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(false);
  expect(mocks.start).not.toHaveBeenCalled();
  state = {};
  view.rerender(<RealTimeConnection />);
  await act(async () => vi.advanceTimersByTimeAsync(60000));
  expect(mocks.read).toHaveBeenCalledTimes(1);
});

it('rejoins role groups after a rename, without removing unchanged permissions', async () => {
  const view = render(<RealTimeConnection />);
  await act(async () => {});
  mocks.read.mockResolvedValue(config(true, 'all', ['reader-new']));
  await act(async () => notify());
  view.rerender(<RealTimeConnection />);
  expect(state.currentUser?.roles).toEqual(['reader-new']);
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(true);
  expect(mocks.restart).toHaveBeenCalledOnce();
});

it('retries a failed read on the fallback interval, then stops polling', async () => {
  render(<RealTimeConnection />);
  await act(async () => {});
  mocks.read
    .mockRejectedValueOnce(new Error('offline'))
    .mockResolvedValue(config(false));
  await act(async () => notify());
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(true);
  await act(async () => vi.advanceTimersByTimeAsync(30000));
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(false);
  await act(async () => vi.advanceTimersByTimeAsync(60000));
  expect(mocks.read).toHaveBeenCalledTimes(3);
});

it('rejoins once when another page publishes new department roles before the connection reads them', async () => {
  const view = render(<RealTimeConnection />);
  await act(async () => {});
  state = {
    ...state,
    currentUser: { userid: 'member', roles: ['reader', 'dept'] },
  };
  view.rerender(<RealTimeConnection />);
  mocks.read.mockResolvedValue(config(true, 'all', ['dept', 'reader']));
  await act(async () => notify());
  view.rerender(<RealTimeConnection />);
  expect(mocks.restart).toHaveBeenCalledOnce();
  mocks.read.mockResolvedValue(config(false, 'all', ['dept', 'reader']));
  await act(async () => notify());
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(false);
});

it('rechecks a concurrent local revision instead of marking a discarded response successful', async () => {
  const view = render(<RealTimeConnection />);
  await act(async () => {});
  const pending = Promise.withResolvers<ReturnType<typeof config>>();
  mocks.read
    .mockReturnValueOnce(pending.promise)
    .mockResolvedValueOnce(config(false));
  await act(async () => notify());
  state = { ...state, rolePermissionRevision: 1 };
  view.rerender(<RealTimeConnection />);
  await act(async () => pending.resolve(config()));
  expect(mocks.read).toHaveBeenCalledTimes(3);
  expect(state.grantedPolicies?.['AbpIdentity.Users']).toBe(false);
});
