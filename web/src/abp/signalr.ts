import {
  type HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  type IRetryPolicy,
  LogLevel,
  type RetryContext,
} from '@microsoft/signalr';
import { getAccessToken, getUserManager } from './oidc';
import { STORAGE_KEYS } from './storageKeys';

const HUB_URL = '/signalr-hubs/notification';

let connection: HubConnection | null = null;
let starting: Promise<void> | null = null;
let handlers: Record<string, (...args: any[]) => void> = {};

const dynamicHandlers = new Map<string, Set<(...args: any[]) => void>>();

export function onRealTimeMessage(
  name: string,
  handler: (...args: any[]) => void,
): () => void {
  let set = dynamicHandlers.get(name);
  if (!set) {
    set = new Set();
    dynamicHandlers.set(name, set);
  }
  set.add(handler);
  connection?.on(name, handler);
  return () => offRealTimeMessage(name, handler);
}

export function offRealTimeMessage(
  name: string,
  handler: (...args: any[]) => void,
): void {
  const set = dynamicHandlers.get(name);
  if (!set) return;
  set.delete(handler);
  if (set.size === 0) {
    dynamicHandlers.delete(name);
  }
  connection?.off(name, handler);
}

let intentionalClose = true;

const FAST_RECONNECT_DELAYS_MS = [0, 1000, 2000, 5000];
const FAST_RECONNECT_WINDOW_MS = 2 * 60 * 1000;
const SLOW_RECONNECT_DELAY_MS = 30_000;

class InfiniteQuickRetryPolicy implements IRetryPolicy {
  nextRetryDelayInMilliseconds(context: RetryContext): number | null {
    if (context.elapsedMilliseconds >= FAST_RECONNECT_WINDOW_MS) {
      return SLOW_RECONNECT_DELAY_MS;
    }
    const index = Math.min(
      context.previousRetryCount,
      FAST_RECONNECT_DELAYS_MS.length - 1,
    );
    return FAST_RECONNECT_DELAYS_MS[index];
  }
}

const RETRY_AFTER_CLOSE_MS = 60_000;
let retryTimer: ReturnType<typeof setTimeout> | null = null;

let available = true;
const availabilityListeners = new Set<(ok: boolean) => void>();

function setAvailable(ok: boolean) {
  if (available === ok) return;
  available = ok;
  availabilityListeners.forEach((fn) => {
    fn(ok);
  });
}

export function isRealTimeAvailable() {
  return available;
}

export function hasRealTimeConnection() {
  return connection != null;
}

export function onRealTimeAvailabilityChange(fn: (ok: boolean) => void) {
  availabilityListeners.add(fn);
  return () => availabilityListeners.delete(fn);
}

async function resolveAccessToken(): Promise<string> {
  const token = await getAccessToken();
  if (token) return token;

  const renew = async () =>
    (await getAccessToken()) ??
    (await getUserManager().signinSilent())?.access_token ??
    '';
  try {
    return navigator.locks
      ? await navigator.locks.request(`${STORAGE_KEYS.oidcPrefix}renew`, renew)
      : await renew();
  } catch {
    return '';
  }
}

function build(): HubConnection {
  return new HubConnectionBuilder()
    .withUrl(HUB_URL, {
      accessTokenFactory: resolveAccessToken,
    })
    .withAutomaticReconnect(new InfiniteQuickRetryPolicy())
    .configureLogging(LogLevel.Warning)
    .build();
}

function scheduleRetryAfterClose() {
  if (retryTimer || intentionalClose) return;
  retryTimer = setTimeout(() => {
    retryTimer = null;
    if (!intentionalClose) {
      void startRealTime();
    }
  }, RETRY_AFTER_CLOSE_MS);
}

function clearRetryTimer() {
  if (retryTimer) {
    clearTimeout(retryTimer);
    retryTimer = null;
  }
}

export async function startRealTime(
  nextHandlers?: Record<string, (...args: any[]) => void>,
): Promise<void> {
  // 外部约束：SignalR 允许同名处理器共存。修改风险：重新订阅前未解绑旧处理器会触发重复刷新。
  const replaced = nextHandlers
    ? Object.fromEntries(
        Object.entries(handlers).filter(([name]) => name in nextHandlers),
      )
    : {};
  if (nextHandlers) {
    handlers = { ...handlers, ...nextHandlers };
  }
  const attachNext = (conn: HubConnection) => {
    Object.entries(nextHandlers ?? {}).forEach(([name, handler]) => {
      const previous = replaced[name];
      if (previous) conn.off(name, previous);
      conn.on(name, handler);
    });
  };
  if (
    connection?.state === HubConnectionState.Connected ||
    connection?.state === HubConnectionState.Reconnecting
  ) {
    if (nextHandlers && connection) attachNext(connection);
    return;
  }
  if (starting) {
    if (nextHandlers && connection) attachNext(connection);
    return starting;
  }

  intentionalClose = false;
  const nextConnection = build();
  connection = nextConnection;

  Object.entries(handlers).forEach(([name, handler]) => {
    nextConnection.on(name, handler);
  });

  dynamicHandlers.forEach((set, name) => {
    set.forEach((handler) => {
      nextConnection.on(name, handler);
    });
  });

  nextConnection.onreconnecting(() => setAvailable(false));
  nextConnection.onreconnected(() => setAvailable(true));
  nextConnection.onclose(() => {
    setAvailable(false);
    scheduleRetryAfterClose();
  });

  const thisStart: Promise<void> = nextConnection
    .start()
    .then(() => setAvailable(true))
    .catch((err) => {
      console.warn('[signalr] connect failed, schedule rebuild', err);
      setAvailable(false);
      scheduleRetryAfterClose();
    })
    .finally(() => {
      if (starting === thisStart) {
        starting = null;
      }
    });

  starting = thisStart;

  return thisStart;
}

export async function stopRealTime(): Promise<void> {
  intentionalClose = true;
  clearRetryTimer();

  const current = connection;
  connection = null;
  starting = null;
  setAvailable(false);

  if (current) {
    await current.stop().catch(() => undefined);
  }
}

export async function restartRealTime(
  nextHandlers?: Record<string, (...args: any[]) => void>,
): Promise<void> {
  await stopRealTime();
  await startRealTime(nextHandlers);
}
