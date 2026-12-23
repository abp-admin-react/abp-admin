import { expectConsoleWarnings } from '@root/tests/expectConsoleWarnings';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const h = vi.hoisted(() => {
  type Handler = (...args: any[]) => void;

  class FakeConnection {
    state = 'Disconnected';
    handlers = new Map<string, Set<Handler>>();
    oncloseCb: (() => void) | null = null;
    onreconnectingCb: (() => void) | null = null;
    onreconnectedCb: (() => void) | null = null;
    startCalls = 0;
    stopCalls = 0;

    async start() {
      this.startCalls += 1;
      this.state = 'Connecting';
      await Promise.resolve();
      this.state = 'Connected';
    }

    async stop() {
      this.stopCalls += 1;
      this.state = 'Disconnected';
      this.oncloseCb?.();
    }

    on(name: string, cb: Handler) {
      let set = this.handlers.get(name);
      if (!set) {
        set = new Set();
        this.handlers.set(name, set);
      }
      set.add(cb);
    }

    off(name: string, cb: Handler) {
      this.handlers.get(name)?.delete(cb);
    }

    has(name: string, cb: Handler) {
      return this.handlers.get(name)?.has(cb) ?? false;
    }

    onreconnecting(cb: () => void) {
      this.onreconnectingCb = cb;
    }

    onreconnected(cb: () => void) {
      this.onreconnectedCb = cb;
    }

    onclose(cb: () => void) {
      this.oncloseCb = cb;
    }
  }

  return {
    FakeConnection,
    created: [] as InstanceType<typeof FakeConnection>[],
    url: undefined as string | undefined,
    accessTokenFactory: undefined as (() => Promise<string>) | undefined,
    reconnectPolicy: undefined as unknown,
    getAccessToken: vi.fn<() => Promise<string | undefined>>(),
    signinSilent: vi.fn(),
  };
});

vi.mock('@microsoft/signalr', () => ({
  HubConnectionState: {
    Disconnected: 'Disconnected',
    Connecting: 'Connecting',
    Connected: 'Connected',
    Reconnecting: 'Reconnecting',
  },
  LogLevel: { Warning: 3 },
  HubConnectionBuilder: class {
    withUrl(
      url: string,
      options: { accessTokenFactory?: () => Promise<string> },
    ) {
      h.url = url;
      h.accessTokenFactory = options?.accessTokenFactory;
      return this;
    }

    withAutomaticReconnect(policy: unknown) {
      h.reconnectPolicy = policy;
      return this;
    }

    configureLogging() {
      return this;
    }

    build() {
      const connection = new h.FakeConnection();
      h.created.push(connection);
      return connection;
    }
  },
}));

vi.mock('./oidc', () => ({
  getAccessToken: () => h.getAccessToken(),
  getUserManager: () => ({ signinSilent: () => h.signinSilent() }),
}));

async function importFresh() {
  return import('./signalr');
}

function invokeAccessTokenFactory(): Promise<string> {
  if (!h.accessTokenFactory) {
    throw new Error('accessTokenFactory 未被 withUrl 捕获');
  }
  return h.accessTokenFactory();
}

describe('signalr', () => {
  beforeEach(() => {
    vi.resetModules();
    h.created.length = 0;
    h.url = undefined;
    h.accessTokenFactory = undefined;
    h.reconnectPolicy = undefined;
    h.getAccessToken.mockReset().mockResolvedValue('token-1');
    h.signinSilent.mockReset();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    vi.useRealTimers();
  });

  it('startRealTime 建立连接并置为可用，handlers 逐个注册', async () => {
    const { startRealTime, isRealTimeAvailable, onRealTimeAvailabilityChange } =
      await importFresh();
    const received: boolean[] = [];
    onRealTimeAvailabilityChange((ok) => received.push(ok));

    const handler = () => {};
    await startRealTime({ ReceiveNotification: handler });

    expect(h.url).toBe('/signalr-hubs/notification');
    const policy = h.reconnectPolicy as
      | {
          nextRetryDelayInMilliseconds(c: {
            previousRetryCount: number;
            elapsedMilliseconds: number;
          }): number | null;
        }
      | undefined;
    if (!policy) throw new Error('重连策略未被 withAutomaticReconnect 记录');
    expect(
      policy.nextRetryDelayInMilliseconds({
        previousRetryCount: 0,
        elapsedMilliseconds: 0,
      }),
    ).toBe(0);
    expect(
      policy.nextRetryDelayInMilliseconds({
        previousRetryCount: 1,
        elapsedMilliseconds: 1000,
      }),
    ).toBe(1000);
    expect(
      policy.nextRetryDelayInMilliseconds({
        previousRetryCount: 2,
        elapsedMilliseconds: 3000,
      }),
    ).toBe(2000);
    expect(
      policy.nextRetryDelayInMilliseconds({
        previousRetryCount: 3,
        elapsedMilliseconds: 5000,
      }),
    ).toBe(5000);
    expect(
      policy.nextRetryDelayInMilliseconds({
        previousRetryCount: 99,
        elapsedMilliseconds: 60_000,
      }),
    ).toBe(5000);
    expect(
      policy.nextRetryDelayInMilliseconds({
        previousRetryCount: 99,
        elapsedMilliseconds: 2 * 60 * 1000,
      }),
    ).toBe(30_000);
    expect(h.created).toHaveLength(1);
    expect(h.created[0].startCalls).toBe(1);
    expect(h.created[0].has('ReceiveNotification', handler)).toBe(true);
    expect(isRealTimeAvailable()).toBe(true);
    expect(received).toEqual([]);
  });

  it('并发 startRealTime 只建一条连接（StrictMode 双调用守卫）', async () => {
    const { startRealTime } = await importFresh();

    await Promise.all([startRealTime({}), startRealTime({})]);

    expect(h.created).toHaveLength(1);
    expect(h.created[0].startCalls).toBe(1);
  });

  it('首次连接失败不抛出，置为不可用并安排 60 秒重建', async () => {
    vi.useFakeTimers();
    const { startRealTime, isRealTimeAvailable, onRealTimeAvailabilityChange } =
      await importFresh();
    const received: boolean[] = [];
    onRealTimeAvailabilityChange((ok) => received.push(ok));

    const error = new Error('connect failed');
    vi.spyOn(h.FakeConnection.prototype, 'start').mockRejectedValueOnce(error);
    expectConsoleWarnings([
      '[signalr] connect failed, schedule rebuild',
      error,
    ]);
    await startRealTime({});

    expect(isRealTimeAvailable()).toBe(false);
    expect(received).toEqual([false]);

    await vi.advanceTimersByTimeAsync(60_000);
    expect(h.created).toHaveLength(2);
    expect(h.created[1].startCalls).toBe(1);
    expect(isRealTimeAvailable()).toBe(true);
  });

  it('stopRealTime 停止连接、置为不可用，且不安排定时重建', async () => {
    vi.useFakeTimers();
    const { startRealTime, stopRealTime, isRealTimeAvailable } =
      await importFresh();

    await startRealTime({});
    await stopRealTime();

    expect(h.created[0].stopCalls).toBe(1);
    expect(isRealTimeAvailable()).toBe(false);

    await vi.advanceTimersByTimeAsync(60_000);
    expect(h.created).toHaveLength(1);
  });

  it('自动重连序列耗尽（onclose）后置为不可用，60 秒后自动重建', async () => {
    vi.useFakeTimers();
    const { startRealTime, isRealTimeAvailable } = await importFresh();

    await startRealTime({});
    expect(h.created).toHaveLength(1);

    h.created[0].state = 'Disconnected';
    h.created[0].oncloseCb?.();
    expect(isRealTimeAvailable()).toBe(false);

    await vi.advanceTimersByTimeAsync(60_000);

    expect(h.created).toHaveLength(2);
    expect(h.created[1].startCalls).toBe(1);
    expect(isRealTimeAvailable()).toBe(true);
  });

  it('onreconnecting / onreconnected 切换可用性并通知监听者', async () => {
    const { startRealTime, onRealTimeAvailabilityChange, isRealTimeAvailable } =
      await importFresh();
    const received: boolean[] = [];
    onRealTimeAvailabilityChange((ok) => received.push(ok));

    await startRealTime({});
    received.length = 0;

    h.created[0].onreconnectingCb?.();
    expect(isRealTimeAvailable()).toBe(false);
    h.created[0].onreconnectedCb?.();
    expect(isRealTimeAvailable()).toBe(true);
    expect(received).toEqual([false, true]);
  });

  it('restartRealTime 丢弃旧连接并建立新连接', async () => {
    const { startRealTime, restartRealTime } = await importFresh();

    await startRealTime({});
    await restartRealTime({});

    expect(h.created).toHaveLength(2);
    expect(h.created[0].stopCalls).toBe(1);
    expect(h.created[1].startCalls).toBe(1);
  });

  it('accessTokenFactory：token 有效时直接返回', async () => {
    const { startRealTime } = await importFresh();
    h.getAccessToken.mockResolvedValue('token-valid');

    await startRealTime({});

    await expect(invokeAccessTokenFactory()).resolves.toBe('token-valid');
    expect(h.signinSilent).not.toHaveBeenCalled();
  });

  it('accessTokenFactory：token 过期时走 signinSilent 静默续期', async () => {
    const { startRealTime } = await importFresh();
    h.getAccessToken.mockResolvedValue(undefined);
    h.signinSilent.mockResolvedValue({ access_token: 'token-renewed' });

    await startRealTime({});

    await expect(invokeAccessTokenFactory()).resolves.toBe('token-renewed');
    expect(h.signinSilent).toHaveBeenCalledTimes(1);
  });

  it('等待同源续期锁期间另一个标签页已更新令牌，直接复用新令牌', async () => {
    const { startRealTime } = await importFresh();
    h.getAccessToken.mockResolvedValue(undefined);
    const request = vi.fn((_name: string, run: () => Promise<string>) => {
      h.getAccessToken.mockResolvedValue('renewed-in-other-tab');
      return run();
    });
    vi.stubGlobal('navigator', { locks: { request } });

    await startRealTime({});

    await expect(invokeAccessTokenFactory()).resolves.toBe(
      'renewed-in-other-tab',
    );
    expect(request).toHaveBeenCalledTimes(1);
    expect(h.signinSilent).not.toHaveBeenCalled();
  });

  it('accessTokenFactory：静默续期也失败时返回空串（由服务端 401 拒绝）', async () => {
    const { startRealTime } = await importFresh();
    h.getAccessToken.mockResolvedValue(undefined);
    h.signinSilent.mockRejectedValue(new Error('no session'));

    await startRealTime({});

    await expect(invokeAccessTokenFactory()).resolves.toBe('');
  });

  it('stopRealTime 后不再重试（初始失败安排的重建定时器被取消）', async () => {
    vi.useFakeTimers();
    const { startRealTime, stopRealTime } = await importFresh();

    const error = new Error('connect failed');
    vi.spyOn(h.FakeConnection.prototype, 'start').mockRejectedValueOnce(error);
    expectConsoleWarnings([
      '[signalr] connect failed, schedule rebuild',
      error,
    ]);
    await startRealTime({});
    await stopRealTime();

    await vi.advanceTimersByTimeAsync(60_000);
    expect(h.created).toHaveLength(1);
  });

  it('onRealTimeMessage：连接前注册先存表、建连时统一挂载；已连接则立即生效', async () => {
    const { onRealTimeMessage, startRealTime } = await importFresh();

    const early = () => {};
    onRealTimeMessage('PredictionTick', early);

    await startRealTime({});
    expect(h.created[0].has('PredictionTick', early)).toBe(true);

    const late = () => {};
    const dispose = onRealTimeMessage('SpotPrice', late);
    expect(h.created[0].has('SpotPrice', late)).toBe(true);
    dispose();
    expect(h.created[0].has('SpotPrice', late)).toBe(false);
  });

  it('Reconnecting 态视为活着：再次 startRealTime 不建第二条连接', async () => {
    const { startRealTime } = await importFresh();

    await startRealTime({});
    h.created[0].state = 'Reconnecting';

    await startRealTime({});

    expect(h.created).toHaveLength(1);
    expect(h.created[0].startCalls).toBe(1);
  });

  it('活连接下传入新 handlers：合并且直接挂当前连接，不重建', async () => {
    const { startRealTime } = await importFresh();

    const first = () => {};
    await startRealTime({ ReceiveNotification: first });

    const second = () => {};
    await startRealTime({ ReceiveUnreadCount: second });

    expect(h.created).toHaveLength(1);
    expect(h.created[0].has('ReceiveNotification', first)).toBe(true);
    expect(h.created[0].has('ReceiveUnreadCount', second)).toBe(true);
  });

  it.each([
    ['不传参数', []],
    ['传空对象', [{}]],
  ] as const)('切换租户时%s重启连接，仍能接收通知', async (_, args) => {
    const { startRealTime, restartRealTime } = await importFresh();

    const handler = () => {};
    await startRealTime({ ReceiveNotification: handler });
    await restartRealTime(...args);

    expect(h.created).toHaveLength(2);
    expect(h.created[1].has('ReceiveNotification', handler)).toBe(true);
  });

  it('动态订阅跨连接重建保持：新连接自动重挂，退订也作用到新连接', async () => {
    vi.useFakeTimers();
    const { onRealTimeMessage, offRealTimeMessage, startRealTime } =
      await importFresh();

    const handler = () => {};
    onRealTimeMessage('PredictionTick', handler);
    await startRealTime({});
    expect(h.created[0].has('PredictionTick', handler)).toBe(true);

    h.created[0].state = 'Disconnected';
    h.created[0].oncloseCb?.();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(h.created).toHaveLength(2);
    expect(h.created[1].has('PredictionTick', handler)).toBe(true);

    offRealTimeMessage('PredictionTick', handler);
    expect(h.created[1].has('PredictionTick', handler)).toBe(false);
  });

  it('静态与动态同名共存：互不覆盖，退订动态不影响静态', async () => {
    const { startRealTime, onRealTimeMessage, offRealTimeMessage } =
      await importFresh();

    const staticHandler = () => {};
    await startRealTime({ ReceiveNotification: staticHandler });

    const dynamicHandler = () => {};
    onRealTimeMessage('ReceiveNotification', dynamicHandler);

    expect(h.created[0].has('ReceiveNotification', staticHandler)).toBe(true);
    expect(h.created[0].has('ReceiveNotification', dynamicHandler)).toBe(true);

    offRealTimeMessage('ReceiveNotification', dynamicHandler);
    expect(h.created[0].has('ReceiveNotification', staticHandler)).toBe(true);
    expect(h.created[0].has('ReceiveNotification', dynamicHandler)).toBe(false);
  });

  it('hasRealTimeConnection：连接对象生命周期判据（start 前 false、建立后 true、stop 后 false）', async () => {
    const { startRealTime, stopRealTime, hasRealTimeConnection } =
      await importFresh();

    expect(hasRealTimeConnection()).toBe(false);
    await startRealTime({});
    expect(hasRealTimeConnection()).toBe(true);
    await stopRealTime();
    expect(hasRealTimeConnection()).toBe(false);
  });

  it('建连窗口（Connecting 态）传入的新 handlers 立即挂到正在建立的连接上', async () => {
    const { startRealTime } = await importFresh();
    const first = () => {};
    const firstPromise = startRealTime({ ReceiveNotification: first });

    const second = () => {};
    const secondPromise = startRealTime({ ReceiveUnreadCount: second });
    expect(h.created).toHaveLength(1);
    expect(h.created[0].state).toBe('Connecting');
    expect(h.created[0].has('ReceiveUnreadCount', second)).toBe(true);

    await Promise.all([firstPromise, secondPromise]);
    expect(h.created[0].state).toBe('Connected');
    expect(h.created[0].has('ReceiveNotification', first)).toBe(true);
  });

  it('同名静态 handler 替换：活连接上先摘旧再挂新（后者胜，不双收）', async () => {
    const { startRealTime } = await importFresh();
    const original = () => {};
    await startRealTime({ ReceiveNotification: original });

    const replacement = () => {};
    await startRealTime({ ReceiveNotification: replacement });

    expect(h.created).toHaveLength(1);
    expect(h.created[0].has('ReceiveNotification', original)).toBe(false);
    expect(h.created[0].has('ReceiveNotification', replacement)).toBe(true);
  });
});
