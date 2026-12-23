import {
  Link,
  Outlet,
  useAccess,
  useModel,
  useSelectedRoutes,
} from '@umijs/max';
import { Result } from 'antd';
import type { ReactNode } from 'react';
import IdleSessionWatcher from '@/components/IdleSessionWatcher';
import ImpersonationBanner from '@/components/ImpersonationBanner';
import RealTimeConnection from '@/components/RealTimeConnection';
import { ListHistoryProvider } from '@/components/table/listHistory';
import WorkspaceTabs from '@/components/WorkspaceTabs';
import { ModuleAvailabilityContext } from '@/hooks/useModuleAvailability';

export default function CurrentPageAccess({
  children,
}: {
  children?: ReactNode;
}) {
  const access = useAccess();
  const { initialState } = useModel('@@initialState');
  const rules = useSelectedRoutes()
    .map(({ route }) => (route as { access?: keyof typeof access }).access)
    .filter((rule) => rule !== undefined);
  const allowed =
    (children !== undefined || rules.length > 0) &&
    rules.every((rule) => access[rule] === true);
  return (
    <>
      <ImpersonationBanner />
      <IdleSessionWatcher />
      <RealTimeConnection />
      {allowed ? (
        <div id="app-main" tabIndex={-1}>
          <ListHistoryProvider
            key={JSON.stringify([
              initialState?.sessionGeneration,
              initialState?.currentTenant?.id,
              initialState?.currentUser?.userid,
              initialState?.rolePermissionRevision,
              initialState?.menuRevision,
              initialState?.moduleAvailability?.version,
              initialState?.dataScopeVersion,
              initialState?.grantedPolicies,
            ])}
          >
            <ModuleAvailabilityContext.Provider
              value={initialState?.moduleAvailability}
            >
              <WorkspaceTabs>{children ?? <Outlet />}</WorkspaceTabs>
            </ModuleAvailabilityContext.Provider>
          </ListHistoryProvider>
        </div>
      ) : (
        <Result
          status="403"
          title="403"
          subTitle="你没有访问此页面的权限"
          extra={<Link to="/welcome">返回工作台</Link>}
        />
      )}
    </>
  );
}
