import {
  createContext,
  type MouseEvent,
  type ReactNode,
  useContext,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import type { GridQuery } from '@/abp/gridQuery';

type Position = {
  detailId?: string;
  query?: GridQuery;
  row?: string;
  top?: number;
  left?: number;
};
const ListHistory = createContext<Map<string, Position> | null>(null);
const maxPositions = 40;

function remember(
  entries: Map<string, Position>,
  key: string,
  position: Position,
) {
  entries.delete(key);
  entries.set(key, { ...position });
  if (entries.size > maxPositions) {
    const oldest = entries.keys().next();
    if (!oldest.done) entries.delete(oldest.value);
  }
}

export function ListHistoryProvider({ children }: { children: ReactNode }) {
  const [entries] = useState(() => new Map<string, Position>());
  return (
    <ListHistory.Provider value={entries}>{children}</ListHistory.Provider>
  );
}

export function listEntryKey(location?: {
  key?: string;
  state?: unknown;
}): string {
  const state = location ? location.state : window.history.state?.usr;
  const key = location ? location.key : window.history.state?.key;
  return typeof state?.listEntryKey === 'string'
    ? state.listEntryKey
    : key || 'default';
}

export function useListHistory(
  name?: string,
  scope?: string,
  detailId?: string,
) {
  const entries = useContext(ListHistory);
  const key =
    name && entries
      ? JSON.stringify([listEntryKey(), window.location.pathname, name, scope])
      : undefined;
  const saved = useMemo(
    () => (key ? entries?.get(key) : undefined),
    [entries, key],
  );
  const current = useRef<Position>({ ...saved });
  const pending = useRef<Position>({ ...saved });
  const previousScope = useRef(scope);
  useLayoutEffect(() => {
    if (previousScope.current !== scope) {
      previousScope.current = scope;
      current.current = {};
      pending.current = {};
    }
    current.current.detailId = detailId;
  }, [detailId, scope]);
  useLayoutEffect(() => {
    if (!entries || !key) return;
    return () => {
      if (!current.current.query) return;
      remember(entries, key, current.current);
    };
  }, [entries, key]);

  return {
    saved,
    loaded(query: GridQuery) {
      if (!entries || !key) return;
      const previous = current.current;
      if (
        previous.row &&
        JSON.stringify(previous.query) !== JSON.stringify(query)
      ) {
        current.current = { detailId: previous.detailId };
        pending.current = {};
      }
      current.current.query = query;
      remember(entries, key, { query });
      const returningDetail = pending.current.detailId;
      pending.current.detailId = undefined;
      return returningDetail;
    },
    onRow: key
      ? () => ({
          onClickCapture(event: MouseEvent<HTMLTableRowElement>) {
            const row = event.currentTarget;
            current.current.row = row.dataset.rowKey;
            current.current.top = row.getBoundingClientRect().top;
            current.current.left =
              row.closest('table')?.parentElement?.scrollLeft;
          },
          ref(row: HTMLTableRowElement | null) {
            if (
              !row ||
              !pending.current.row ||
              row.dataset.rowKey !== pending.current.row
            )
              return;
            const position = pending.current;
            position.row = undefined;
            requestAnimationFrame(() => {
              if (
                pending.current !== position ||
                !row.isConnected ||
                document.activeElement !== document.body ||
                !row.getClientRects().length
              )
                return;
              const table = row.closest('table')?.parentElement;
              if (table && position.left) table.scrollLeft = position.left;
              if (position.top !== undefined)
                window.scrollBy(
                  0,
                  row.getBoundingClientRect().top - position.top,
                );
              row.focus({ preventScroll: true });
            });
          },
          tabIndex: -1,
        })
      : undefined,
  };
}
