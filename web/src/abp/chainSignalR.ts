import * as SignalR from '@microsoft/signalr';
import { getAccessToken, onSessionChanged } from './oidc';


export interface ChainScanProgressPayload {
  symbol: string;
  lastScannedBlock?: number;
  latestChainHead?: number;
  blocksBehind?: number;
  lastScanAt?: string;
  isEnabled: boolean;
}

export type ChainConnState = 'connecting' | 'connected' | 'disconnected';

type ProgressListener = (item: ChainScanProgressPayload) => void;
type ConnListener = (state: ChainConnState) => void;

let connection: SignalR.HubConnection | null = null;
const progressListeners = new Set<ProgressListener>();
const changes = {
  ChainDepositChanged: new Set<() => void>(),
  ChainSweepChanged: new Set<() => void>(),
  ChainVaultCheck: new Set<() => void>(),
  ChainHotWalletChanged: new Set<() => void>(),
};
const connListeners = new Set<ConnListener>();

let connState: ChainConnState = 'disconnected';
let startRetry = 0;
let retryTimer: ReturnType<typeof setTimeout> | null = null;
let subscriptions = 0;
let offSession: (() => void) | undefined;

const lastProgress = new Map<string, ChainScanProgressPayload>();

const setConn = (s: ChainConnState) => {
  if (connState === s) return;
  connState = s;
  connListeners.forEach((fn) => {
    fn(s);
  });
};

const scheduleRetry = () => {
  if (retryTimer != null || !subscriptions) return;
  const delay = Math.min(1000 * 2 ** startRetry, 10_000);
  startRetry += 1;
  retryTimer = setTimeout(() => {
    retryTimer = null;
    startConn();
  }, delay);
};

const getToken = async (): Promise<string> => (await getAccessToken()) ?? '';

const ensureConn = () => {
  if (connection) return connection;

  const conn = new SignalR.HubConnectionBuilder()
    .configureLogging(SignalR.LogLevel.Warning)
    .withUrl('/signalr-hubs/chain-status', {
      accessTokenFactory: getToken,
    })
    .withAutomaticReconnect({
      nextRetryDelayInMilliseconds: (ctx) =>
        ctx.previousRetryCount < 12 ? 5000 : null,
    })
    .build();

  connection = conn;
  connection.keepAliveIntervalInMilliseconds = 15_000;
  connection.serverTimeoutInMilliseconds = 30_000;

  connection.onclose(() => {
    if (connection !== conn) return;
    setConn('disconnected');
    scheduleRetry();
  });
  connection.onreconnecting(() => {
    if (connection === conn) setConn('connecting');
  });
  connection.onreconnected(() => {
    if (connection === conn) setConn('connected');
  });

  connection.on('ChainScanProgress', (item: ChainScanProgressPayload) => {
    if (connection !== conn || !item?.symbol) return;
    lastProgress.set(item.symbol, item);
    progressListeners.forEach((fn) => {
      fn(item);
    });
  });
  for (const [name, listeners] of Object.entries(changes)) {
    connection.on(name, () => {
      if (connection !== conn) return;
      listeners.forEach((fn) => {
        fn();
      });
    });
  }

  return connection;
};

const startConn = () => {
  const conn = ensureConn();
  if (conn.state === SignalR.HubConnectionState.Disconnected) {
    setConn('connecting');
    conn
      .start()
      .then(() => {
        if (connection !== conn) return;
        startRetry = 0;
        setConn('connected');
      })
      .catch(() => {
        if (connection !== conn) return;
        setConn('disconnected');
        scheduleRetry();
      });
  } else if (conn.state === SignalR.HubConnectionState.Connected) {
    setConn('connected');
  }
  return conn;
};

const resetConnection = () => {
  if (retryTimer !== null) clearTimeout(retryTimer);
  retryTimer = null;
  startRetry = 0;
  const old = connection;
  connection = null;
  lastProgress.clear();
  setConn('disconnected');
  void old?.stop().catch(() => {});
};

function subscribe<T extends unknown[]>(
  listeners: Set<(...args: T) => void>,
  fn: (...args: T) => void,
) {
  const listener = (...args: T) => fn(...args);
  listeners.add(listener);
  if (++subscriptions === 1) {
    offSession = onSessionChanged(() => {
      resetConnection();
      if (subscriptions) startConn();
    });
    startConn();
  }
  return () => {
    if (!listeners.delete(listener) || --subscriptions > 0) return;
    offSession?.();
    offSession = undefined;
    resetConnection();
  };
}

export const getChainProgressReplay = (): ChainScanProgressPayload[] => [
  ...lastProgress.values(),
];

export const onChainConnState = (fn: ConnListener) => {
  fn(connState);
  return subscribe(connListeners, fn);
};

export const onChainScanProgress = (fn: ProgressListener) =>
  subscribe(progressListeners, fn);
export const onChainDepositChanged = (fn: () => void) =>
  subscribe(changes.ChainDepositChanged, fn);
export const onChainSweepChanged = (fn: () => void) =>
  subscribe(changes.ChainSweepChanged, fn);
export const onChainVaultCheck = (fn: () => void) =>
  subscribe(changes.ChainVaultCheck, fn);
export const onChainHotWalletChanged = (fn: () => void) =>
  subscribe(changes.ChainHotWalletChanged, fn);
