import { QueryClient } from '@tanstack/react-query';
import type { AppInitialState } from './app';

export const queryClient = new QueryClient();

export function workbenchQueryKey(state?: AppInitialState) {
  return [
    'workbench',
    state?.currentTenant?.id ?? 'host',
    state?.currentUser?.userid,
    state?.sessionGeneration,
    state?.dataScopeVersion,
  ] as const;
}
