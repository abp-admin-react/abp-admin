import { PageContainer } from '@ant-design/pro-components';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useAccess, useAppData, useIntl, useModel } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Modal,
  Space,
  Table,
  type TableColumnsType,
  Tag,
} from 'antd';
import { useRef, useState } from 'react';
import { resolveModuleEntry } from '@/abp/moduleEntry';
import {
  getModuleManagement,
  type ManagedModule,
  type ModuleChange,
  type ModuleChangePreview,
  previewModuleChange,
  updateModuleManagement,
} from '@/abp/moduleManagement';
import { pageBreadcrumb } from '@/components/PageHelp';
import { localSorter } from '@/components/table/localValues';
import { useLocalRows } from '@/components/table/useLocalRows';

import english from '@/locales/en-US/modules';

const managementKey = ['module-management'] as const;

function hasModuleMessage(id: string): id is keyof typeof english {
  return Object.hasOwn(english, id);
}

type PreviewDialog = {
  module: ManagedModule;
  change: ModuleChange;
  preview: ModuleChangePreview;
};

export default function ModulesPage() {
  const access = useAccess();
  const { clientRoutes } = useAppData();
  const intl = useIntl();
  const { setInitialState } = useModel('@@initialState');
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const moduleQuery = useQuery({
    queryKey: managementKey,
    queryFn: getModuleManagement,
    enabled: access.canViewModuleManagement,
  });
  const [dialog, setDialog] = useState<PreviewDialog>();
  const [pending, setPending] = useState(false);
  const inFlight = useRef(false);
  const state = moduleQuery.data;
  const modules = state?.modules ?? [];
  const t = (id: keyof typeof english, values?: Record<string, string>) =>
    intl.formatMessage({ id, defaultMessage: english[id] }, values);
  const moduleName = (id: string) => {
    const key = `pages.modules.name.${id}`;
    return hasModuleMessage(key)
      ? t(key)
      : (modules.find((module) => module.id === id)?.displayName ?? id);
  };
  const moduleList = (ids: string[]) =>
    new Intl.ListFormat(intl.locale, { type: 'unit' }).format(
      ids.map(moduleName),
    );
  const actionLabel = (id: string, enabled: boolean) =>
    t(enabled ? 'pages.modules.enableTitle' : 'pages.modules.disableTitle', {
      module: moduleName(id),
    });
  const suspensionKey =
    dialog && !dialog.change.isEnabled
      ? `pages.modules.suspension.${dialog.module.id}`
      : undefined;
  const pageTitle = t('pages.modules.title');

  async function showPreview(module: ManagedModule) {
    if (
      !state?.initialized ||
      !access.canUpdateModuleManagement ||
      inFlight.current
    ) {
      return;
    }
    const change = {
      moduleId: module.id,
      isEnabled: !module.isEnabled,
      expectedVersion: state.version,
    };
    inFlight.current = true;
    setPending(true);
    try {
      const preview = await previewModuleChange(change);
      setDialog({ module, change, preview });
    } catch {
      message.error(t('pages.modules.previewError'));
      await moduleQuery.refetch();
    } finally {
      inFlight.current = false;
      setPending(false);
    }
  }

  async function applyChange() {
    if (
      !dialog?.preview.canApply ||
      !access.canUpdateModuleManagement ||
      inFlight.current
    ) {
      return;
    }
    inFlight.current = true;
    setPending(true);
    try {
      const updated = await updateModuleManagement(dialog.change);
      queryClient.setQueryData(managementKey, updated);
      setInitialState((current) => ({
        ...current,
        moduleAvailability: {
          version: updated.version,
          initialized: updated.initialized,
          states: Object.fromEntries(
            updated.modules.map(({ id, isEnabled }) => [id, isEnabled]),
          ),
        },
      }));
      setDialog(undefined);
      void queryClient.invalidateQueries({ queryKey: ['workbench'] });
      message.success(t('pages.modules.updateSuccess'));
    } catch {
      setDialog(undefined);
      message.error(t('pages.modules.updateError'));
      await moduleQuery.refetch();
    } finally {
      inFlight.current = false;
      setPending(false);
    }
  }

  const columns: TableColumnsType<
    ManagedModule & { name: string; status: string; related: string }
  > = [
    {
      sorter: localSorter('name'),
      title: t('pages.modules.column.module'),
      dataIndex: 'name',
      render: (_, module) => moduleName(module.id),
    },
    {
      sorter: localSorter('status'),
      title: t('pages.modules.column.status'),
      dataIndex: 'status',
      render: (_, module) =>
        !state?.initialized ? (
          <Tag>{t('pages.modules.status.pending')}</Tag>
        ) : module.isEnabled ? (
          <Tag color="success">{t('pages.modules.status.enabled')}</Tag>
        ) : (
          <Tag>{t('pages.modules.status.disabled')}</Tag>
        ),
    },
    {
      sorter: localSorter('related'),
      title: t('pages.modules.column.dependencies'),
      dataIndex: 'related',
      render: (_, module) => moduleList(module.dependencies) || '—',
    },
    {
      title: t('pages.modules.column.actions'),
      render: (_, module) => {
        const configurationPath = resolveModuleEntry(
          module.configurationPath,
          clientRoutes,
          access,
        );
        const historyPath = resolveModuleEntry(
          module.historyPath,
          clientRoutes,
          access,
        );
        return (
          <Space wrap>
            {configurationPath && (
              <Link
                to={configurationPath}
                aria-label={t('pages.modules.configureLabel', {
                  module: moduleName(module.id),
                })}
              >
                {t('pages.modules.configure')}
              </Link>
            )}
            {historyPath && (
              <Link
                to={historyPath}
                aria-label={t('pages.modules.historyLabel', {
                  module: moduleName(module.id),
                })}
              >
                {t('pages.modules.history')}
              </Link>
            )}
            {access.canUpdateModuleManagement && (
              <Button
                disabled={!state?.initialized || pending}
                danger={module.isEnabled}
                aria-label={actionLabel(module.id, !module.isEnabled)}
                onClick={() => void showPreview(module)}
              >
                {t(
                  module.isEnabled
                    ? 'pages.modules.disable'
                    : 'pages.modules.enable',
                )}
              </Button>
            )}
          </Space>
        );
      },
    },
  ];
  const grid = useLocalRows<
    ManagedModule & { name: string; status: string; related: string }
  >(
    modules.map((m) => ({
      ...m,
      name: moduleName(m.id),
      related: moduleList(m.dependencies),
      status: !state?.initialized
        ? t('pages.modules.status.pending')
        : m.isEnabled
          ? t('pages.modules.status.enabled')
          : t('pages.modules.status.disabled'),
    })),
    {
      name: '平台模块',
      columns,
      keywordFields: ['id', 'name', 'status', 'related'],
    },
  );

  return (
    <PageContainer
      title={pageTitle}
      breadcrumb={pageBreadcrumb(
        t('pages.modules.platform'),
        pageTitle,
        t('pages.modules.help'),
      )}
    >
      {moduleQuery.isError && (
        <Alert
          type="error"
          showIcon
          title={t('pages.modules.fetchError')}
          action={
            <Button onClick={() => void moduleQuery.refetch()}>
              {t('pages.modules.retry')}
            </Button>
          }
          style={{ marginBottom: 12 }}
        />
      )}
      {state && !state.initialized && (
        <Alert
          type="warning"
          showIcon
          title={t('pages.modules.uninitialized')}
          style={{ marginBottom: 12 }}
        />
      )}

      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <Table<ManagedModule & { name: string; status: string; related: string }>
        size="middle"
        scroll={{ x: 'max-content' }}
        aria-label="平台模块"
        rowKey="id"
        columns={columns}
        loading={moduleQuery.isLoading}
        dataSource={grid.dataSource}
        pagination={{ defaultPageSize: 20, hideOnSinglePage: true }}
      />

      <Modal
        open={!!dialog}
        title={dialog && actionLabel(dialog.module.id, dialog.change.isEnabled)}
        onCancel={() => {
          if (!inFlight.current) setDialog(undefined);
        }}
        footer={
          dialog?.preview.canApply ? undefined : (
            <Button onClick={() => setDialog(undefined)}>
              {t('pages.modules.close')}
            </Button>
          )
        }
        confirmLoading={pending}
        onOk={() => void applyChange()}
        okText={t('pages.modules.confirm')}
        okButtonProps={{ danger: dialog?.change.isEnabled === false }}
        cancelText={t('pages.modules.cancel')}
        mask={{ closable: false }}
      >
        {dialog &&
          (dialog.preview.canApply ? (
            <>
              {suspensionKey && hasModuleMessage(suspensionKey) && (
                <p>{t(suspensionKey)}</p>
              )}
              <ul>
                {dialog.preview.changes.map((change) => (
                  <li key={change.moduleId}>
                    {moduleName(change.moduleId)} ·{' '}
                    {t(
                      change.isEnabled
                        ? 'pages.modules.enable'
                        : 'pages.modules.disable',
                    )}
                  </li>
                ))}
              </ul>
            </>
          ) : (
            <Alert
              type="warning"
              showIcon
              title={t('pages.modules.blocked')}
              description={t('pages.modules.blockedBy', {
                modules: moduleList(dialog.preview.blockingModuleIds),
              })}
            />
          ))}
      </Modal>
    </PageContainer>
  );
}
