import { useEffect } from 'react';

export function trailingRefresh(reload: () => Promise<void>) {
  let active: Promise<void> | undefined;
  let pending = false;
  let stopped = false;
  return {
    run() {
      if (stopped) return Promise.resolve();
      pending = true;
      if (!active) {
        active = (async () => {
          try {
            while (pending && !stopped) {
              pending = false;
              await reload();
            }
          } finally {
            active = undefined;
          }
        })();
      }
      return active;
    },
    stop() { stopped = true; },
  };
}

export function useChainRecordRefresh(
  reload: (background: boolean) => Promise<void>,
  subscribe?: (changed: () => void) => () => void,
) {
  useEffect(() => {
    let stopped = false;
    let burst: ReturnType<typeof setTimeout> | undefined;
    const refresh = trailingRefresh(async () => {
      if (document.visibilityState === 'visible') await reload(true);
    });
    let timer: ReturnType<typeof setTimeout>;
    const poll = async () => {
      await refresh.run();
      if (!stopped) timer = setTimeout(poll, 5_000);
    };
    timer = setTimeout(poll, 5_000);
    const off = subscribe?.(() => {
      clearTimeout(burst);
      burst = setTimeout(() => {
        burst = undefined;
        void refresh.run();
      }, 200);
    });
    return () => {
      stopped = true;
      refresh.stop();
      clearTimeout(timer);
      clearTimeout(burst);
      off?.();
    };
  }, [reload, subscribe]);
}
