import { history, useModel } from '@umijs/max';
import type React from 'react';
import { useEffect, useEffectEvent, useRef } from 'react';
import { getApplicationConfiguration } from '@/abp/config';
import { getAccessTokenSnapshot, onSessionChanged } from '@/abp/oidc';
import { applySessionPermissions } from '@/abp/rolePermissionSession';
import {
  isRealTimeAvailable,
  onRealTimeAvailabilityChange,
  onRealTimeMessage,
  restartRealTime,
  startRealTime,
  stopRealTime,
} from '@/abp/signalr';
import { getTenantId } from '@/abp/tenant';
import { notificationRealTimeHandlers } from '@/components/NotificationBell/realTimeHandlers';
import { refreshEmployeeDirectory } from '@/hooks/useEmployeeDirectoryRefresh';
import { queryClient } from '@/queryClient';
import { LOGIN_RETRY_PATH } from '@/utils/redirect';

const RealTimeConnection: React.FC = () => {
  const { initialState, setInitialState } = useModel('@@initialState');
  const userId = initialState?.currentUser?.userid;
  const generation = initialState?.sessionGeneration;
  const signalrEnabled = initialState?.signalrEnabled ?? true;
  const current = useEffectEvent(() => initialState);
  const roles = JSON.stringify(
    [...new Set(initialState?.currentUser?.roles)].sort(),
  );
  const joined = useRef<{ session: string; roles: string } | undefined>(
    undefined,
  );
  useEffect(() => {
    const session = JSON.stringify([userId, generation]);
    const previous = joined.current;
    joined.current = userId && signalrEnabled ? { session, roles } : undefined;
    if (
      previous?.session === session &&
      joined.current &&
      previous.roles !== roles
    ) {
      void restartRealTime();
    }
  }, [userId, generation, signalrEnabled, roles]);

  const expire = useEffectEvent(
    async (expected: typeof initialState, signal: AbortSignal) => {
      const live = current();
      if (
        signal.aborted ||
        !live?.sessionGeneration ||
        live.sessionGeneration !== expected?.sessionGeneration ||
        live.currentUser?.userid !== expected.currentUser?.userid ||
        live.currentTenant?.id !== expected.currentTenant?.id
      )
        return;
      void stopRealTime();
      queryClient.removeQueries();
      history.replace(LOGIN_RETRY_PATH);
      await setInitialState((latest) =>
        latest?.sessionGeneration === live.sessionGeneration
          ? {
              ...latest,
              sessionGeneration: undefined,
              currentUser: undefined,
              grantedPolicies: {},
            }
          : latest,
      );
    },
  );

  const verify = useEffectEvent(async (signal: AbortSignal) => {
    let expected = current();
    const read = async () => {
      const tenant = expected?.currentTenant?.id ?? undefined;
      const storedTenant = getTenantId();
      if (storedTenant && storedTenant !== tenant) {
        await expire(expected, signal);
        return undefined;
      }
      try {
        const response = await getApplicationConfiguration(signal);
        if (
          response.currentUser?.isAuthenticated &&
          response.currentUser.id === expected?.currentUser?.userid &&
          (response.currentTenant?.id ?? undefined) === tenant
        )
          return response;
      } catch (error) {
        if (
          (error as { response?: { status?: number } } | null)?.response
            ?.status !== 401
        ) {
          if (signal.aborted) return undefined;
          const credential = await getAccessTokenSnapshot();
          if (
            credential &&
            (!credential.userId ||
              credential.userId === expected?.currentUser?.userid)
          )
            throw error;
        }
      }
      await expire(expected, signal);
      return undefined;
    };
    let config = await read();
    if (!config) return true;
    if (signal.aborted) return false;
    let state = current();
    if (
      state?.sessionGeneration === expected?.sessionGeneration &&
      state?.rolePermissionRevision !== expected?.rolePermissionRevision
    ) {
      expected = state;
      config = await read();
      if (!config) return true;
      if (signal.aborted) return false;
      state = current();
      if (state?.rolePermissionRevision !== expected?.rolePermissionRevision)
        return false;
    }
    const verified = config;
    const next = applySessionPermissions(state, expected, verified);
    if (!next || next === state) return true;

    queryClient.removeQueries();
    await setInitialState((latest) =>
      signal.aborted
        ? latest
        : applySessionPermissions(latest, expected, verified),
    );
    if (
      !signal.aborted &&
      next.moduleAvailability !== state?.moduleAvailability
    ) {
      void queryClient.invalidateQueries({ queryKey: ['workbench'] });
      void queryClient.invalidateQueries({ queryKey: ['module-management'] });
    }
    return !signal.aborted;
  });

  useEffect(() => {
    if (!userId) {
      void stopRealTime();
      return;
    }
    let request: AbortController | undefined;
    let lastSuccess = 0;
    let retryNeeded = false;
    let disposed = false;
    const refresh = () => {
      if (disposed) return;
      retryNeeded = false;
      request?.abort();
      const controller = new AbortController();
      request = controller;
      void verify(controller.signal)
        .then((verified) => {
          if (controller.signal.aborted) return;
          if (verified === false) retryNeeded = true;
          else {
            lastSuccess = Date.now();
          }
        })
        .catch(() => {
          if (!controller.signal.aborted) retryNeeded = true;
        })
        .finally(() => {
          if (request === controller) request = undefined;
        });
    };
    const visible = () => {
      if (!request && document.visibilityState === 'visible') refresh();
    };
    const offSession = onSessionChanged(refresh);
    const offMessage = onRealTimeMessage('AccessChanged', refresh);
    const offAvailability = onRealTimeAvailabilityChange((up) => {
      if (up) {
        refresh();
        refreshEmployeeDirectory();
      }
    });
    const returnToPage = () => {
      if (document.visibilityState === 'visible') refreshEmployeeDirectory();
      visible();
    };
    document.addEventListener('visibilitychange', returnToPage);
    window.addEventListener('focus', visible);
    const fallback = setInterval(() => {
      if (
        !request &&
        (retryNeeded ||
          !signalrEnabled ||
          !isRealTimeAvailable() ||
          Date.now() - lastSuccess >= 300000)
      )
        visible();
    }, 30000);
    if (signalrEnabled)
      void startRealTime({
        ...notificationRealTimeHandlers,
        EmployeeDirectoryChanged: refreshEmployeeDirectory,
      }).then(refresh);
    else void stopRealTime();
    return () => {
      disposed = true;
      offSession();
      offMessage();
      offAvailability();
      document.removeEventListener('visibilitychange', returnToPage);
      window.removeEventListener('focus', visible);
      clearInterval(fallback);
      request?.abort();
    };
  }, [userId, generation, signalrEnabled]);

  return null;
};

export default RealTimeConnection;
