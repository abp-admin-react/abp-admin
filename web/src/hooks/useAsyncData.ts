import { useCallback, useEffect, useRef, useState } from 'react';

export function useAsyncData<T>(fetcher: () => Promise<T>) {
  const fetcherRef = useRef(fetcher);
  fetcherRef.current = fetcher;
  const seqRef = useRef(0);

  const [data, setData] = useState<T>();
  const [loading, setLoading] = useState(false);

  const refresh = useCallback(async () => {
    const seq = ++seqRef.current;
    setLoading(true);
    try {
      const result = await fetcherRef.current();
      if (seq !== seqRef.current) return;
      setData(result);
    } finally {
      if (seq === seqRef.current) {
        setLoading(false);
      }
    }
  }, []);

  useEffect(() => {
    refresh().catch(() => undefined);
  }, [refresh]);

  return { data, loading, refresh };
}
